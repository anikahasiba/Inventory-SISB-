using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class SaleRepository : ISaleRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public SaleRepository(ApplicationDbContext dbContext) => _dbContext = dbContext;

        public async Task<List<Sale>> GetAllAsync() =>
            await _dbContext.Sales.AsNoTracking()
                .Include(s => s.Customer)
                .Include(s => s.CreatedByUser)
                .Include(s => s.Items).ThenInclude(i => i.Product)
                .OrderByDescending(s => s.SaleDate).ToListAsync();

        public async Task<Sale?> GetByIdAsync(int id) =>
            await _dbContext.Sales
                .Include(s => s.Customer)
                .Include(s => s.CreatedByUser)
                .Include(s => s.Items).ThenInclude(i => i.Product)
                .Include(s => s.Payments)
                .FirstOrDefaultAsync(s => s.SaleId == id);

        public async Task<List<Sale>> GetUnpaidByCustomerIdAsync(int customerId) =>
            await _dbContext.Sales.AsNoTracking()
                .Where(s => s.CustomerId == customerId &&
                            s.Status == SaleStatus.Confirmed &&
                            s.Total > s.PaidAmount)
                .OrderByDescending(s => s.SaleDate).ToListAsync();

        public async Task AddAsync(Sale sale)
        {
            ArgumentNullException.ThrowIfNull(sale);
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            try
            {
                if (sale.Items == null || sale.Items.Count == 0)
                    throw new InvalidOperationException("Add at least one product to the sale.");

                Customer? customer = null;
                if (sale.CustomerId.HasValue)
                {
                    customer = await _dbContext.Customers.FirstOrDefaultAsync(c =>
                        c.CustomerId == sale.CustomerId.Value && c.IsActive);
                    if (customer == null)
                        throw new InvalidOperationException("The selected customer is not active or no longer exists.");
                }

                decimal calculatedSubtotal = 0;
                var saleMovements = new List<StockMovement>();
                foreach (var item in sale.Items)
                {
                    if (item.Quantity <= 0 || item.Quantity != decimal.Truncate(item.Quantity))
                        throw new InvalidOperationException("Product quantity must be a positive whole number.");
                    if (item.UnitPrice <= 0 || item.Discount < 0 || item.Discount > item.Quantity * item.UnitPrice)
                        throw new InvalidOperationException("Sale item price or discount is invalid.");

                    var product = await _dbContext.Products.FirstOrDefaultAsync(p =>
                        p.ProductId == item.ProductId && p.IsActive);
                    if (product == null)
                        throw new InvalidOperationException("A selected product was not found or is inactive.");
                    if (product.StockCount < item.Quantity)
                        throw new InvalidOperationException($"Insufficient stock for {product.Name}. Available: {product.StockCount}.");

                    item.Product = product;
                    item.UnitCost = product.WAC;
                    product.StockCount -= checked(decimal.ToInt32(item.Quantity));
                    calculatedSubtotal += (item.Quantity * item.UnitPrice) - item.Discount;

                    var movement = new StockMovement
                    {
                        ProductId = product.ProductId,
                        Type = StockMovementType.Sale,
                        Quantity = -item.Quantity,
                        ReferenceType = "Sale",
                        Reason = "Stock deducted for checkout",
                        CreatedBy = sale.CreatedBy,
                        CreatedAt = DateTime.UtcNow
                    };
                    _dbContext.StockMovements.Add(movement);
                    saleMovements.Add(movement);
                }

                sale.SaleDate = DateTime.UtcNow;
                sale.Status = SaleStatus.Confirmed;
                sale.InvoiceNo = $"INV-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid().ToString("N")[..5].ToUpperInvariant()}";
                foreach (var movement in saleMovements)
                    movement.Reason = "Stock deducted for invoice " + sale.InvoiceNo;
                sale.Subtotal = calculatedSubtotal;

                if (sale.Discount < 0 || sale.Discount > sale.Subtotal)
                    throw new InvalidOperationException("Discount cannot exceed the subtotal.");
                sale.Total = sale.Subtotal - sale.Discount;
                if (sale.PaidAmount < 0 || sale.PaidAmount > sale.Total)
                    throw new InvalidOperationException("Paid amount must be between zero and the sale total.");

                var outstanding = sale.Total - sale.PaidAmount;
                if (customer == null && outstanding > 0)
                    throw new InvalidOperationException("A walk-in sale must be paid in full. Select a customer to record credit.");

                if (customer != null)
                {
                    var nextDue = customer.DueBalance + outstanding;
                    if (customer.CreditLimit > 0 && nextDue > customer.CreditLimit)
                        throw new InvalidOperationException($"The sale would exceed {customer.Name}'s credit limit.");
                    customer.DueBalance = nextDue;
                }

                await _dbContext.Sales.AddAsync(sale);

                if (customer != null && sale.PaidAmount > 0)
                {
                    await _dbContext.CustomerPayments.AddAsync(new CustomerPayment
                    {
                        Customer = customer,
                        Sale = sale,
                        ReceivedBy = sale.CreatedBy,
                        Amount = sale.PaidAmount,
                        PaymentMethod = sale.PaymentMethod,
                        PaymentDate = sale.SaleDate
                    });
                }

                await _dbContext.SaveChangesAsync();
                foreach (var movement in saleMovements)
                    movement.ReferenceId = sale.SaleId;

                _dbContext.AuditLogs.Add(new AuditLog
                {
                    UserId = sale.CreatedBy,
                    Entity = "Sale",
                    Action = "Create",
                    NewValue = $"Invoice {sale.InvoiceNo}; SaleId={sale.SaleId}; Total={sale.Total:N2}; Paid={sale.PaidAmount:N2}; CustomerId={sale.CustomerId?.ToString() ?? "Walk-in"}",
                    CreatedAt = DateTime.UtcNow
                });

                if (customer != null && sale.PaidAmount > 0)
                {
                    _dbContext.AuditLogs.Add(new AuditLog
                    {
                        UserId = sale.CreatedBy,
                        Entity = "CustomerPayment",
                        Action = "Create",
                        NewValue = $"Initial receipt for invoice {sale.InvoiceNo}; Amount={sale.PaidAmount:N2}; Method={sale.PaymentMethod}",
                        CreatedAt = DateTime.UtcNow
                    });
                }

                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task UpdateAsync(Sale sale)
        {
            var existing = await _dbContext.Sales.Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.SaleId == sale.SaleId);
            if (existing == null) throw new KeyNotFoundException("Sale not found.");
            if (existing.Status != SaleStatus.Draft)
                throw new InvalidOperationException("Only draft sales can be edited.");

            existing.CustomerId = sale.CustomerId;
            existing.PaymentMethod = sale.PaymentMethod;
            existing.Discount = sale.Discount;
            existing.PaidAmount = sale.PaidAmount;
            await _dbContext.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var sale = await _dbContext.Sales.Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.SaleId == id);
            if (sale == null) return;
            if (sale.Status != SaleStatus.Draft)
                throw new InvalidOperationException("Only draft sales can be deleted.");
            _dbContext.Sales.Remove(sale);
            await _dbContext.SaveChangesAsync();
        }
    }
}