namespace SISB.Facade.Interface
{
    public interface IEmailNotificationService
    {
        Task SendAsync(string to, string subject, string htmlBody);
    }
}
