using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Http;

namespace TicketWorker.Services
{
    public class TicketEmailService : ITicketEmailService
    {
        private readonly ILogger<TicketEmailService> _logger;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly string _smtpHost;
        private readonly int _smtpPort;
        private readonly string? _smtpUsername;
        private readonly string? _smtpPassword;
        private readonly string? _fromAddress;
        private readonly string _fromName;
        private readonly string _badgeFunctionUrl;

        public bool IsConfigured =>
            IsConfiguredValue(_smtpUsername) &&
            IsConfiguredValue(_smtpPassword) &&
            IsConfiguredValue(_fromAddress);

        public TicketEmailService(
            IConfiguration configuration,
            IHttpClientFactory httpClientFactory,
            ILogger<TicketEmailService> logger)
        {
            _logger = logger;
            _httpClientFactory = httpClientFactory;
            _smtpHost = configuration["Email:SmtpHost"] ?? "in-v3.mailjet.com";
            _smtpPort = int.TryParse(configuration["Email:SmtpPort"], out var port) ? port : 587;
            _smtpUsername = configuration["Email:SmtpUsername"];
            _smtpPassword = configuration["Email:SmtpPassword"];
            _fromAddress = configuration["Email:FromAddress"];
            _fromName = configuration["Email:FromName"] ?? "EventPulse";
            _badgeFunctionUrl = configuration["Services:BadgeFunctionUrl"]
                ?? "http://badge-function/api/badges/generate";

            if (!IsConfigured)
            {
                _logger.LogWarning(
                    "Mailjet SMTP email delivery is disabled. Configure Email__SmtpUsername, Email__SmtpPassword, and Email__FromAddress to enable it.");
            }
        }

        public async Task SendConfirmationEmailAsync(
            string recipientEmail,
            string recipientName,
            string sessionTitle,
            decimal amountPaid,
            Guid bookingId,
            CancellationToken cancellationToken)
        {
            if (!IsConfigured)
            {
                throw new InvalidOperationException("Mailjet SMTP email delivery is not configured.");
            }

            var badgeUrl = $"{_badgeFunctionUrl}?bookingId={bookingId}" +
                $"&name={Uri.EscapeDataString(recipientName)}" +
                $"&session={Uri.EscapeDataString(sessionTitle)}";
            var httpClient = _httpClientFactory.CreateClient();
            using var badgeResponse = await httpClient.GetAsync(badgeUrl, cancellationToken);
            if (!badgeResponse.IsSuccessStatusCode)
            {
                var responseBody = await badgeResponse.Content.ReadAsStringAsync(cancellationToken);
                throw new HttpRequestException(
                    $"BadgeFunction returned HTTP {(int)badgeResponse.StatusCode}: {responseBody}");
            }

            var badgeContentType = badgeResponse.Content.Headers.ContentType?.MediaType;
            if (badgeContentType != "image/png")
            {
                throw new InvalidDataException(
                    $"BadgeFunction returned unexpected content type '{badgeContentType ?? "unknown"}'.");
            }

            var badgeBytes = await badgeResponse.Content.ReadAsByteArrayAsync(cancellationToken);
            using var qrStream = new MemoryStream(badgeBytes);
            using var message = new MailMessage
            {
                From = new MailAddress(_fromAddress!, _fromName),
                Subject = $"Your conference pass for {sessionTitle}",
                Body = BuildEmailBody(recipientName, sessionTitle, amountPaid, bookingId),
                IsBodyHtml = true
            };

            message.To.Add(new MailAddress(recipientEmail));
            message.Attachments.Add(new Attachment(qrStream, $"EventPulse-pass-{bookingId}.png", "image/png"));

            using var smtpClient = new SmtpClient(_smtpHost, _smtpPort)
            {
                EnableSsl = true,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(_smtpUsername, _smtpPassword),
                Timeout = 30000
            };

            try
            {
                await smtpClient.SendMailAsync(message, cancellationToken);
                _logger.LogInformation("Confirmation email sent to {Recipient} for booking {BookingId}.",
                    recipientEmail, bookingId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Failed to send confirmation email for booking {BookingId}.", bookingId);
                throw;
            }
        }

        private static string BuildEmailBody(
            string recipientName,
            string sessionTitle,
            decimal amountPaid,
            Guid bookingId)
        {
            var safeName = WebUtility.HtmlEncode(recipientName);
            var safeSession = WebUtility.HtmlEncode(sessionTitle);

            return $"""
                <html>
                  <body style="font-family: Arial, sans-serif; color: #0f172a;">
                    <h2>Your EventPulse pass is confirmed</h2>
                    <p>Hello {safeName},</p>
                    <p>Your booking for <strong>{safeSession}</strong> is confirmed.</p>
                    <p><strong>Booking reference:</strong> {bookingId}<br />
                       <strong>Total:</strong> {amountPaid:C}</p>
                    <p>Your QR pass is attached to this email. Please present it at check-in.</p>
                  </body>
                </html>
                """;
        }

        private static bool IsConfiguredValue(string? value) =>
            !string.IsNullOrWhiteSpace(value) &&
            !value.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);
    }
}
