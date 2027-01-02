using Microsoft.EntityFrameworkCore;
using System.Data;
using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Framework.Time;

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
                .FirstOrDefaultAsync(s => s.SaleId == id);
        }

        public async Task AddAsync(Sale sale)
        {
            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                if (sale.Items == null || !sale.Items.Any())
                    throw new InvalidOperationException(
                        "Add at least one product to the sale.");

                if (!Enum.IsDefined(typeof(PaymentMethod), sale.PaymentMethod) ||
                    sale.PaymentMethod == PaymentMethod.SslCommerz)
                    throw new InvalidOperationException("Select a supported payment method.");

                foreach (var item in sale.Items)
                {
                    if (item.Quantity <= 0 ||
                        item.Quantity != decimal.Truncate(item.Quantity))
                    {
                        throw new InvalidOperationException(
                            "Product quantity must be a positive whole number.");
                    }

                    var product = await _dbContext.Products
                        .FirstOrDefaultAsync(p =>
                            p.ProductId == item.ProductId && p.IsActive);

                    if (product == null)
                        throw new InvalidOperationException(
                            "A selected product was not found or is inactive.");

                    if (product.StockCount < item.Quantity)
                        throw new InvalidOperationException(
                            $"Insufficient stock for {product.Name}. Available: {product.StockCount}.");

                    // A sale consumes stock at the current moving-average cost.
                    // Selling does not change WAC; this value is saved on the sale line
                    // so later returns can restore stock at its original cost.
                    product.WAC = InventoryCosting.GetEffectiveWac(
                        product.StockCount,
                        product.WAC,
                        product.PurchasePrice);

                    item.Product = product;
                    item.UnitCost = product.WAC;

                    product.StockCount -= (int)item.Quantity;

                    _dbContext.StockMovements.Add(new StockMovement
                    {
                        ProductId = product.ProductId,
                        Type = StockMovementType.Sale,
                        Quantity = -item.Quantity,
                        ReferenceType = "Sale",
                        Reason = "Stock deducted for invoice " + sale.InvoiceNo,
                        CreatedBy = sale.CreatedBy,
                        CreatedAt = DateTime.UtcNow
                    });
                }

                sale.SaleDate = DateTime.UtcNow;
                sale.Status = SaleStatus.Confirmed;
                sale.InvoiceNo = "INV-" +
                    BangladeshTime.Now.ToString("yyyyMMddHHmmssfff");

                sale.Subtotal = sale.Items.Sum(i =>
                    i.Quantity * i.UnitPrice - i.Discount);

                sale.Total = sale.Subtotal - sale.Discount;

                if (sale.Total < 0)
                    throw new InvalidOperationException(
                        "Discount cannot exceed the subtotal.");

                if (sale.PaidAmount < 0 || sale.PaidAmount > sale.Total)
                    throw new InvalidOperationException(
                        "Paid amount must be between zero and the sale total.");

                if (sale.PaymentMethod == PaymentMethod.Credit)
                {
                    if (!sale.CustomerId.HasValue)
                        throw new InvalidOperationException(
                            "A customer is required for credit sales.");

                    var customer = await _dbContext.Customers
                        .FirstOrDefaultAsync(c =>
                            c.CustomerId == sale.CustomerId.Value && c.IsActive);

                    if (customer == null)
                        throw new InvalidOperationException(
                            "The selected customer is inactive or missing.");

                    var newDue = sale.Total - sale.PaidAmount;
                    if (customer.DueBalance + newDue > customer.CreditLimit)
                        throw new InvalidOperationException(
                            "The sale exceeds the customer's available credit limit.");

                    if (sale.Total > 0m && sale.PaidAmount >= sale.Total)
                        throw new InvalidOperationException(
                            "A fully paid sale must use Cash, Card or Mobile Banking instead of Credit.");

                    if (sale.PaidAmount > 0m)
                    {
                        if (sale.InitialPaymentMethod is not (PaymentMethod.Cash or PaymentMethod.Card or PaymentMethod.MobileBanking))
                            throw new InvalidOperationException(
                                "The initial credit-sale deposit must use Cash, Card or Mobile Banking.");

                        if (sale.InitialPaymentMethod is (PaymentMethod.Card or PaymentMethod.MobileBanking) &&
                            string.IsNullOrWhiteSpace(sale.InitialPaymentReferenceNumber))
                            throw new InvalidOperationException(
                                "Enter the card or mobile banking reference for the initial deposit.");

                        sale.Payments.Add(new CustomerPayment
                        {
                            CustomerId = customer.CustomerId,
                            Sale = sale,
                            ReceivedBy = sale.CreatedBy,
                            Amount = sale.PaidAmount,
                            PaymentMethod = sale.InitialPaymentMethod,
                            PaymentDate = DateTime.UtcNow,
                            ReferenceNumber = sale.InitialPaymentReferenceNumber
                        });
                    }

                    customer.DueBalance += newDue;
                }
                else if (sale.PaidAmount != sale.Total)
                {
                    throw new InvalidOperationException(
                        "Non-credit sales must be paid in full.");
                }

                await _dbContext.Sales.AddAsync(sale);
                await _dbContext.SaveChangesAsync();

                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // Draft-only update. Confirmed sales must use the return workflow.
        public async Task UpdateAsync(Sale sale)
        {
            var existing = await _dbContext.Sales
                .Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.SaleId == sale.SaleId);

            if (existing == null)
                throw new KeyNotFoundException("Sale not found.");

            if (existing.Status != SaleStatus.Draft)
                throw new InvalidOperationException(
                    "Only draft sales can be edited.");

            existing.CustomerId = sale.CustomerId;
            existing.PaymentMethod = sale.PaymentMethod;
            existing.Discount = sale.Discount;
            existing.PaidAmount = sale.PaidAmount;

            await _dbContext.SaveChangesAsync();
        }

        // Draft-only delete.
        public async Task DeleteAsync(int id)
        {
            var sale = await _dbContext.Sales
                .Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.SaleId == id);

            if (sale == null)
                return;

            if (sale.Status != SaleStatus.Draft)
                throw new InvalidOperationException(
                    "Only draft sales can be deleted.");

            _dbContext.Sales.Remove(sale);
            await _dbContext.SaveChangesAsync();
        }
    }
}