namespace SISB.Entities
{
    public enum PaymentMethod
    {
        Cash,
        Card,
        MobileBanking,
        Credit,

        // Retained only so historical sales rows can still be materialized.
        // SSLCOMMERZ is no longer offered for new sales.
        SslCommerz
    }
}
