namespace SISB.Entities
{
    public enum PaymentMethod
    {
        Cash,
        Card,
        MobileBanking,
        Credit,
        [System.ComponentModel.DataAnnotations.Display(Name = "SSLCOMMERZ")]
        SslCommerz
    }
}
