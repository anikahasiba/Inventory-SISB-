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

        public Task<Dictionary<int, decimal>> GetReservedReturnQuantitiesAsync(int saleId) =>
            _saleReturnRepository.GetReservedReturnQuantitiesAsync(saleId);

        public async Task AddSaleReturnAsync(SaleReturn saleReturn)
        {
            ArgumentNullException.ThrowIfNull(saleReturn);
            await _saleReturnRepository.AddAsync(saleReturn);
        }

        public Task ApproveSaleReturnAsync(int id, string managerId) =>
            _saleReturnRepository.ApproveAsync(id, managerId);

        public Task RejectSaleReturnAsync(int id, string managerId, string reason) =>
            _saleReturnRepository.RejectAsync(id, managerId, reason);

        // Requests and completed return transactions are immutable.
        public Task<bool> UpdateSaleReturnAsync(SaleReturn saleReturn) =>
            Task.FromResult(false);

        public Task<bool> DeleteSaleReturnAsync(int id) =>
            Task.FromResult(false);
    }
}
