using SISB.Entities;

namespace SISB.Facade.Interface
{
    public interface ISslCommerzPaymentService
    {
        Task<string> InitiateAsync(
            Sale sale, Customer customer,
            string successUrl, string failUrl, string cancelUrl, string ipnUrl,
            CancellationToken cancellationToken = default);

        Task<bool> CompleteAsync(string tranId, string validationId, CancellationToken cancellationToken = default);
        Task MarkFailedAsync(string tranId, string status, CancellationToken cancellationToken = default);
    }
}