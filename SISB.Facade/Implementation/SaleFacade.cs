using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class SaleFacade : ISaleFacade
    {
        private readonly ISaleRepository _saleRepository;
        public SaleFacade(ISaleRepository saleRepository) => _saleRepository = saleRepository;

        public Task<List<Sale>> GetSalesAsync() => _saleRepository.GetAllAsync();
        public Task<Sale?> GetSaleByIdAsync(int id) => _saleRepository.GetByIdAsync(id);
        public Task<List<Sale>> GetUnpaidSalesByCustomerIdAsync(int customerId) =>
            _saleRepository.GetUnpaidByCustomerIdAsync(customerId);

        public async Task AddSaleAsync(Sale sale)
        {
            ArgumentNullException.ThrowIfNull(sale);
            await _saleRepository.AddAsync(sale);
        }

        public async Task<bool> UpdateSaleAsync(Sale sale)
        {
            ArgumentNullException.ThrowIfNull(sale);
            if (await _saleRepository.GetByIdAsync(sale.SaleId) == null) return false;
            await _saleRepository.UpdateAsync(sale);
            return true;
        }

        public async Task<bool> DeleteSaleAsync(int id)
        {
            if (await _saleRepository.GetByIdAsync(id) == null) return false;
            await _saleRepository.DeleteAsync(id);
            return true;
        }
    }
}