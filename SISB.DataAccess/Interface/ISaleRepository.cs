using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface ISaleRepository
    {
        Task<List<Sale>> GetAllAsync();
        Task<Sale?> GetByIdAsync(int id);
        Task<List<Sale>> GetUnpaidByCustomerIdAsync(int customerId);
        Task AddAsync(Sale sale);
        Task UpdateAsync(Sale sale);
        Task DeleteAsync(int id);
    }
}