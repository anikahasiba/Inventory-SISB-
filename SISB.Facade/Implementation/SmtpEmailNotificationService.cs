using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using SISB.Facade.Interface;

namespace SISB.Facade.Implementation
{
    public sealed class SmtpEmailNotificationService : IEmailNotificationService
    {
        private readonly IConfiguration _configuration;

        public SmtpEmailNotificationService(IConfiguration configuration) =>
            _configuration = configuration;

        public async Task SendAsync(string to, string subject, string htmlBody)
        {
            var settings = _configuration.GetSection("Smtp");
            var host = settings["Host"];
            var from = settings["FromAddress"];

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
                throw new InvalidOperationException("SMTP is not configured. Set Smtp:Host and Smtp:FromAddress.");

            var port = int.TryParse(settings["Port"], out var parsedPort) ? parsedPort : 587;
            var enableSsl = !bool.TryParse(settings["EnableSsl"], out var ssl) || ssl;
            var username = settings["Username"];
            var password = settings["Password"];

            using var message = new MailMessage(from, to, subject, htmlBody)
            {
                IsBodyHtml = true
            };

            using var client = new SmtpClient(host, port)
            {
                EnableSsl = enableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                UseDefaultCredentials = false
            };

            if (!string.IsNullOrWhiteSpace(username))
                client.Credentials = new NetworkCredential(username, password);

            await client.SendMailAsync(message);
        }
    }
}
