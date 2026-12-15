using SISB.Entities;

namespace SISB.DataAccess.Interface
{
    public interface IForecastResultRepository
    {
        Task<List<ForecastResult>> GetAllAsync();
        Task<ForecastResult?> GetByIdAsync(int id);
        Task AddAsync(ForecastResult forecastResult);
        Task AddRangeAsync(IEnumerable<ForecastResult> forecastResults);
        Task UpdateAsync(ForecastResult forecastResult);
        Task DeleteAsync(int id);
    }
}
