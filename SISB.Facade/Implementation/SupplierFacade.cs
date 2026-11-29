using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class SupplierFacade : ISupplierFacade
    {
        private readonly ISupplierRepository _supplierRepository;

        public SupplierFacade(ISupplierRepository supplierRepository)
        {
            _supplierRepository = supplierRepository;
        }

        public Task<List<Supplier>> GetSuppliersAsync()
            => _supplierRepository.GetAllAsync();

        public Task<Supplier?> GetSupplierByIdAsync(int id)
            => _supplierRepository.GetByIdAsync(id);

        public async Task AddSupplierAsync(Supplier supplier)
        {
            ArgumentNullException.ThrowIfNull(supplier);

            supplier.Name = supplier.Name.Trim();
            supplier.Phone = supplier.Phone?.Trim();
            supplier.Email = supplier.Email?.Trim();
            supplier.Address = supplier.Address?.Trim();
            supplier.PaymentTerms = supplier.PaymentTerms?.Trim();
            supplier.Balance = 0m; // Payables are derived from purchase and payment records.
            supplier.IsActive = true;

            await _supplierRepository.AddAsync(supplier);
        }

        public async Task<bool> UpdateSupplierAsync(Supplier supplier)
        {
            ArgumentNullException.ThrowIfNull(supplier);

            var existing = await _supplierRepository.GetByIdAsync(supplier.SupplierId);
            if (existing == null)
                return false;

            existing.Name = supplier.Name.Trim();
            existing.Phone = supplier.Phone?.Trim();
            existing.Email = supplier.Email?.Trim();
            existing.Address = supplier.Address?.Trim();
            existing.PaymentTerms = supplier.PaymentTerms?.Trim();
            existing.LeadTimeDays = supplier.LeadTimeDays;
            existing.IsActive = supplier.IsActive;
            // Balance must only change through supplier-payment and receipt workflows.

            await _supplierRepository.UpdateAsync(existing);
            return true;
        }

        public async Task<bool> DeleteSupplierAsync(int id)
        {
            var existing = await _supplierRepository.GetByIdAsync(id);
            if (existing == null)
                return false;

            // Retain suppliers referenced by historic orders/payments.
            existing.IsActive = false;
            await _supplierRepository.UpdateAsync(existing);
            return true;
        }
    }
}