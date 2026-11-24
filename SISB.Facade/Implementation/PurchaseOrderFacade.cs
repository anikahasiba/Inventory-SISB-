using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class PurchaseOrderFacade : IPurchaseOrderFacade
    {
        private readonly IPurchaseOrderRepository _repository;

        public PurchaseOrderFacade(IPurchaseOrderRepository repository)
        {
            _repository = repository;
        }

        public async Task<List<PurchaseOrder>> GetPurchaseOrdersAsync()
        {
            return await _repository.GetAllAsync();
        }

        public async Task<PurchaseOrder?> GetPurchaseOrderByIdAsync(int id)
        {
            return await _repository.GetByIdAsync(id);
        }

        public async Task AddPurchaseOrderAsync(PurchaseOrder purchaseOrder)
        {
            ArgumentNullException.ThrowIfNull(purchaseOrder);
            await _repository.AddAsync(purchaseOrder);
        }

        public async Task<bool> UpdatePurchaseOrderAsync(PurchaseOrder purchaseOrder)
        {
            ArgumentNullException.ThrowIfNull(purchaseOrder);

            var existing = await _repository.GetByIdAsync(
                purchaseOrder.PurchaseOrderId);

            if (existing == null)
                return false;

            await _repository.UpdateAsync(purchaseOrder);
            return true;
        }

        public async Task<bool> DeletePurchaseOrderAsync(int id)
        {
            var existing = await _repository.GetByIdAsync(id);

            if (existing == null)
                return false;

            await _repository.DeleteAsync(id);
            return true;
        }
    }
}