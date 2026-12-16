using SISB.DataAccess.Interface;
using SISB.Entities;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public class SaleReturnFacade : ISaleReturnFacade
    {
        private readonly ISaleReturnRepository _saleReturnRepository;

        public SaleReturnFacade(ISaleReturnRepository saleReturnRepository) =>
            _saleReturnRepository = saleReturnRepository;

        public Task<List<SaleReturn>> GetSaleReturnsAsync() =>
            _saleReturnRepository.GetAllAsync();

        public Task<SaleReturn?> GetSaleReturnByIdAsync(int id) =>
            id <= 0 ? Task.FromResult<SaleReturn?>(null) : _saleReturnRepository.GetByIdAsync(id);

        public Task<Dictionary<int, decimal>> GetReturnedQuantitiesAsync(int saleId) =>
            _saleReturnRepository.GetReturnedQuantitiesAsync(saleId);

        public async Task AddSaleReturnAsync(SaleReturn saleReturn)
        {
            ArgumentNullException.ThrowIfNull(saleReturn);
            await _saleReturnRepository.AddAsync(saleReturn);
        }

        // Posted return transactions are immutable and can only be corrected by a reversing return.
        public Task<bool> UpdateSaleReturnAsync(SaleReturn saleReturn) =>
            Task.FromResult(false);

        public Task<bool> DeleteSaleReturnAsync(int id) =>
            Task.FromResult(false);
    }
}
