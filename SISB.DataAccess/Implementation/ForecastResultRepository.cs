using Microsoft.EntityFrameworkCore;
using SISB.DataAccess.Interface;
using SISB.Entities;

namespace SISB.DataAccess.Implementation
{
    public class ForecastResultRepository : IForecastResultRepository
    {
        private readonly ApplicationDbContext _dbContext;

        public ForecastResultRepository(ApplicationDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<ForecastResult>> GetAllAsync() =>
            await _dbContext.ForecastResults.OrderByDescending(x => x.ForecastResultId).ToListAsync();

        public async Task<ForecastResult?> GetByIdAsync(int id) =>
            await _dbContext.ForecastResults.FindAsync(id);

        public async Task AddAsync(ForecastResult forecastResult)
        {
            await _dbContext.ForecastResults.AddAsync(forecastResult);
            await _dbContext.SaveChangesAsync();
        }

        public async Task AddRangeAsync(IEnumerable<ForecastResult> forecastResults)
        {
            var items = forecastResults.ToList();
            if (items.Count == 0) return;
            await _dbContext.ForecastResults.AddRangeAsync(items);
            await _dbContext.SaveChangesAsync();
        }

        public async Task UpdateAsync(ForecastResult forecastResult)
        {
            _dbContext.ForecastResults.Update(forecastResult);
            await _dbContext.SaveChangesAsync();
        }

        public async Task DeleteAsync(int id)
        {
            var item = await _dbContext.ForecastResults.FindAsync(id);
            if (item == null) return;
            _dbContext.ForecastResults.Remove(item);
            await _dbContext.SaveChangesAsync();
        }
    }
}
