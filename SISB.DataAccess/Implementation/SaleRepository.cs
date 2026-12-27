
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
        // Save a POS sale before redirecting to the hosted gateway. No stock is deducted
        // until the gateway transaction has been validated server-to-server.
        public async Task AddPendingOnlineSaleAsync(Sale sale)
        {
            if (sale.Items == null || sale.Items.Count == 0)
                throw new InvalidOperationException("Add at least one product to the sale.");
            if (string.IsNullOrWhiteSpace(sale.SslCommerzTranId))
                throw new InvalidOperationException("A gateway transaction ID is required.");

            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                foreach (var item in sale.Items)
                {
                    if (item.Quantity <= 0 || item.Quantity != decimal.Truncate(item.Quantity))
                        throw new InvalidOperationException("Product quantity must be a positive whole number.");
                }

                foreach (var group in sale.Items.GroupBy(item => item.ProductId))
                {
                    var product = await _dbContext.Products.FirstOrDefaultAsync(p => p.ProductId == group.Key && p.IsActive);
                    if (product == null)
                        throw new InvalidOperationException("A selected product was not found or is inactive.");
                    var requestedQuantity = group.Sum(item => item.Quantity);
                    if (product.StockCount < requestedQuantity)
                        throw new InvalidOperationException($"Insufficient stock for {product.Name}. Available: {product.StockCount}.");
                    foreach (var item in group)
                        item.UnitCost = product.WAC;
                }

                sale.InvoiceNo = "INV-" + BangladeshTime.Now.ToString("yyyyMMddHHmmssfff");
                sale.SaleDate = DateTime.UtcNow;
                sale.Subtotal = sale.Items.Sum(i => i.Quantity * i.UnitPrice - i.Discount);
                sale.Total = sale.Subtotal - sale.Discount;
                if (sale.Total <= 0 || sale.Discount < 0)
                    throw new InvalidOperationException("The sale total must be greater than zero and discount cannot be negative.");

                sale.PaymentMethod = PaymentMethod.SslCommerz;
                sale.PaidAmount = 0m;
                sale.Status = SaleStatus.Draft;
                sale.SslCommerzPaymentStatus = "PENDING";

                _dbContext.Sales.Add(sale);
                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // Called only after SSLCOMMERZ validation API confirms the exact amount,
        // currency and transaction ID. The operation is idempotent for repeated callbacks.
        public async Task<bool> ConfirmOnlinePaymentAsync(
            string tranId, string validationId, string? bankTranId, string? cardType)
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            try
            {
                var sale = await _dbContext.Sales
                    .Include(s => s.Items)
                    .FirstOrDefaultAsync(s => s.SslCommerzTranId == tranId);

                if (sale == null)
                    return false;

                if (sale.Status == SaleStatus.Confirmed && sale.SslCommerzPaymentStatus == "PAID")
                {
                    await transaction.CommitAsync();
                    return true;
                }

                if (sale.Status != SaleStatus.Draft || sale.SslCommerzPaymentStatus != "PENDING")
                    return false;

                foreach (var item in sale.Items)
                {
                    var product = await _dbContext.Products
                        .FirstOrDefaultAsync(p => p.ProductId == item.ProductId && p.IsActive);
                    if (product == null || product.StockCount < item.Quantity)
                        throw new InvalidOperationException(
                            $"Payment was verified, but stock could not be committed for product ID {item.ProductId}. Manual reconciliation is required.");

                    product.StockCount -= (int)item.Quantity;
                    item.UnitCost = product.WAC;
                    _dbContext.StockMovements.Add(new StockMovement
                    {
                        ProductId = product.ProductId,
                        Type = StockMovementType.Sale,
                        Quantity = -item.Quantity,
                        ReferenceType = "Sale",
                        Reason = "Stock deducted after verified SSLCOMMERZ payment for invoice " + sale.InvoiceNo,
                        CreatedBy = sale.CreatedBy,
                        CreatedAt = DateTime.UtcNow
                    });
                }

                sale.Status = SaleStatus.Confirmed;
                sale.PaidAmount = sale.Total;
                sale.SslCommerzPaymentStatus = "PAID";
                sale.SslCommerzValidationId = validationId;
                sale.SslCommerzBankTranId = bankTranId;
                sale.SslCommerzCardType = cardType;
                sale.SslCommerzPaidAt = DateTime.UtcNow;

                if (sale.CustomerId.HasValue)
                {
                    _dbContext.CustomerPayments.Add(new CustomerPayment
                    {
                        CustomerId = sale.CustomerId.Value,
                        SaleId = sale.SaleId,
                        ReceivedBy = sale.CreatedBy,
                        Amount = sale.Total,
                        PaymentMethod = PaymentMethod.SslCommerz,
                        PaymentDate = DateTime.UtcNow,
                        ReferenceNumber = tranId
                    });
                }

                await _dbContext.SaveChangesAsync();
                await transaction.CommitAsync();
                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task MarkOnlinePaymentFailedAsync(string tranId, string status)
        {
            var sale = await _dbContext.Sales.FirstOrDefaultAsync(s => s.SslCommerzTranId == tranId);
            if (sale == null || sale.SslCommerzPaymentStatus == "PAID")
                return;

            sale.SslCommerzPaymentStatus = status;
            if (sale.Status == SaleStatus.Draft)
                sale.Status = SaleStatus.Voided;

            await _dbContext.SaveChangesAsync();
        }

}
