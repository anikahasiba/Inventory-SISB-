using System.ComponentModel.DataAnnotations;

namespace SISB.Entities.Forecasting
{
    public sealed class DailyDemandRecord
    {
        public DateOnly Date { get; set; }
        [Range(typeof(decimal), "0", "999999999", ErrorMessage = "Demand quantity cannot be negative.")]
        public decimal Quantity { get; set; }
    }
}
