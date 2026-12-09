using System.Net;
using System.Net.Mail;
using MDMS.Application.Phase2Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Phase2Operations;

public sealed class SmtpEmailService(IConfiguration config, ILogger<SmtpEmailService> logger) : IEmailDeliveryService
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(config["Smtp:Host"]) &&
        !string.IsNullOrWhiteSpace(config["Smtp:From"] ?? config["Smtp:Username"]);

    public async Task<bool> SendAsync(string toEmail, string subject, string htmlBody, CancellationToken ct = default)
    {
        var host = config["Smtp:Host"];
        var from = config["Smtp:From"] ?? config["Smtp:Username"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            return false;

        try
        {
            using var message = new MailMessage(from, toEmail, subject, htmlBody) { IsBodyHtml = true };
            var port = int.TryParse(config["Smtp:Port"], out var p) ? p : 587;
            var enableSsl = !bool.TryParse(config["Smtp:EnableSsl"], out var ssl) || ssl;
            using var client = new SmtpClient(host, port) { EnableSsl = enableSsl };
            var username = config["Smtp:Username"];
            if (!string.IsNullOrWhiteSpace(username))
                client.Credentials = new NetworkCredential(username, config["Smtp:Password"]);
            await client.SendMailAsync(message, ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "SMTP delivery failed for {Subject}.", subject);
            return false;
        }
    }
}
