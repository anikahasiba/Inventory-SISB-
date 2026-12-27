using System.ComponentModel.DataAnnotations;

namespace SISB.Entities.Forecasting
{
    public sealed class MlHistoryPoint
    {
        public DateOnly Date { get; set; }
        [Range(0d, double.MaxValue, ErrorMessage = "Historical sales quantity cannot be negative.")]
        public double Sales { get; set; }
    }
}
