using System.Data;
using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class SaleRepository : ISaleRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public SaleRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<Sale>> GetAllAsync()
        {
            return await _dbContext.Sales
                .AsNoTracking()
                .Include(s => s.Customer)
                .Include(s => s.CreatedByUser)
                .Include(s => s.Items)
                    .ThenInclude(i => i.Product)
                .OrderByDescending(s => s.SaleDate)
                .ToListAsync();
        }

        public async Task<Sale?> GetByIdAsync(int id)
        {
            return await _dbContext.Sales
                .Include(s => s.Customer)
                .Include(s => s.CreatedByUser)
                .Include(s => s.Items)
                    .ThenInclude(i => i.Product)
                .Include(s => s.Returns)
                    .ThenInclude(r => r.Items)
                .Include(s => s.Payments)
                .FirstOrDefaultAsync(s => s.SaleId == id);
        }

        public async Task AddAsync(Sale sale)
        {
            ArgumentNullException.ThrowIfNull(sale);

            // Serializable isolation prevents two concurrent checkouts from selling
            // the same last units based on stale stock values.
            await using var transaction = await _dbContext.Database
                .BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                if (sale.Items == null || sale.Items.Count == 0)
                    throw new InvalidOperationException("Add at least one product to the sale.");

                if (string.IsNullOrWhiteSpace(sale.CreatedBy))
                    throw new InvalidOperationException("A signed-in user is required to create a sale.");

                if (sale.Discount < 0)
                    throw new InvalidOperationException("Sale discount cannot be negative.");

                var productIds = sale.Items.Select(i => i.ProductId).Distinct().ToList();
                var products = await _dbContext.Products
                    .Where(p => productIds.Contains(p.ProductId) && p.IsActive)
                    .ToDictionaryAsync(p => p.ProductId);

                if (products.Count != productIds.Count)
                    throw new InvalidOperationException("A selected product was not found or is inactive.");

                foreach (var item in sale.Items)
                {
                    if (item.Quantity <= 0 ||
                        item.Quantity != decimal.Truncate(item.Quantity) ||
                        item.Quantity > int.MaxValue)
                    {
                        throw new InvalidOperationException(
                            "Product quantity must be a positive whole number.");
                    }

                    if (item.UnitPrice <= 0)
                        throw new InvalidOperationException("Selling price must be greater than zero.");

                    var lineGross = item.Quantity * item.UnitPrice;
                    if (item.Discount < 0 || item.Discount > lineGross)
                        throw new InvalidOperationException("A line discount is outside the permitted range.");

                    item.Product = products[item.ProductId];
                    item.UnitCost = item.Product.WAC;
                }

                // Aggregate identical product lines before applying stock changes.
                foreach (var grouped in sale.Items.GroupBy(i => i.ProductId))
                {
                    var product = products[grouped.Key];
                    var requiredQuantity = grouped.Sum(i => i.Quantity);

                    if (requiredQuantity > product.StockCount)
                        throw new InvalidOperationException(
                            $"Insufficient stock for {product.Name}. Available: {product.StockCount}.");

                    product.StockCount -= checked((int)requiredQuantity);
                }

                sale.Subtotal = sale.Items.Sum(i =>
                    (i.Quantity * i.UnitPrice) - i.Discount);

                if (sale.Discount > sale.Subtotal)
                    throw new InvalidOperationException("Discount cannot exceed the subtotal.");

                sale.Total = sale.Subtotal - sale.Discount;

                if (sale.PaidAmount < 0 || sale.PaidAmount > sale.Total)
                    throw new InvalidOperationException(
                        "Paid amount must be between zero and the sale total.");

                var outstanding = sale.Total - sale.PaidAmount;
                Customer? customer = null;
                if (sale.CustomerId.HasValue)
                {
                    customer = await _dbContext.Customers
                        .FirstOrDefaultAsync(c => c.CustomerId == sale.CustomerId.Value);
                    if (customer == null || !customer.IsActive)
                        throw new InvalidOperationException("The selected customer is not active.");
                }

                if (outstanding > 0)
                {
                    if (customer == null)
                        throw new InvalidOperationException("A customer is required for a credit sale.");

                    var projectedDue = customer.DueBalance + outstanding;
                    if (customer.CreditLimit <= 0 || projectedDue > customer.CreditLimit)
                        throw new InvalidOperationException("The sale would exceed the customer's credit limit.");

                    customer.DueBalance = projectedDue;
                }

                sale.SaleDate = DateTime.UtcNow;
                sale.Status = SaleStatus.Confirmed;
                sale.InvoiceNo = $"INV-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}"[..30];

                await _dbContext.Sales.AddAsync(sale);
                await _dbContext.SaveChangesAsync(); // Generate SaleId inside the transaction.

                foreach (var grouped in sale.Items.GroupBy(i => i.ProductId))
                {
                    var product = products[grouped.Key];
                    _dbContext.StockMovements.Add(new StockMovement
                    {
                        ProductId = product.ProductId,
                        Type = StockMovementType.Sale,
                        Quantity = -grouped.Sum(i => i.Quantity),
                        ReferenceType = "Sale",
                        ReferenceId = sale.SaleId,
                        Reason = $"Stock deducted for invoice {sale.InvoiceNo}",
                        CreatedBy = sale.CreatedBy,
                        CreatedAt = sale.SaleDate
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

        // Confirmed sales are immutable; corrections use the return workflow.
        public async Task UpdateAsync(Sale sale)
        {
            var existing = await _dbContext.Sales
                .Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.SaleId == sale.SaleId);

            if (existing == null)
                throw new KeyNotFoundException("Sale not found.");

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
            var sale = await _dbContext.Sales
                .Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.SaleId == id);

            if (sale == null)
                return;

            if (sale.Status != SaleStatus.Draft)
                throw new InvalidOperationException("Only draft sales can be deleted.");

            _dbContext.Sales.Remove(sale);
            await _dbContext.SaveChangesAsync();
        }
    }
}