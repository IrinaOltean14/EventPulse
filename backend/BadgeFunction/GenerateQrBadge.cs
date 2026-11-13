using System.Net;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Logging;
using QRCoder;

namespace EventPulse.BadgeFunction;

public class GenerateQrBadge
{
    private readonly ILogger<GenerateQrBadge> _logger;

    public GenerateQrBadge(ILogger<GenerateQrBadge> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// HTTP-triggered Serverless Function.
    /// URL: GET /api/badges/generate?bookingId=...&name=...&session=...
    /// Produces: image/png stream
    /// </summary>
    [Function("GenerateQrBadge")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "badges/generate")] HttpRequestData req)
    {
        _logger.LogInformation(">>> [FaaS] QR Badge Generation function invoked.");

        // 1. Parse parameters from the URL query string
        var query = System.Web.HttpUtility.ParseQueryString(req.Url.Query);
        var bookingId = query["bookingId"];
        var attendeeName = query["name"] ?? "Conference Attendee";
        var sessionName = query["session"] ?? "General Keynote";

        if (string.IsNullOrWhiteSpace(bookingId))
        {
            _logger.LogWarning(">>> [FaaS] Missing required query parameter: bookingId");
            var badResponse = req.CreateResponse(HttpStatusCode.BadRequest);
            await badResponse.WriteStringAsync("Error: 'bookingId' query parameter is required.");
            return badResponse;
        }

        // 2. Build the verifiable payload to bake inside the QR code
        var badgePayload = new
        {
            Issuer = "EventPulse.Conference",
            BookingId = bookingId,
            Attendee = attendeeName,
            Session = sessionName,
            GeneratedAtUtc = DateTime.UtcNow.ToString("o"),
            Checksum = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes($"{bookingId}:{attendeeName}")))
        };

        string qrString = JsonSerializer.Serialize(badgePayload);

        // 3. Generate QR code bytes using QRCoder (in-memory PNG)
        using var qrGenerator = new QRCodeGenerator();
        using var qrCodeData = qrGenerator.CreateQrCode(qrString, QRCodeGenerator.ECCLevel.M);
        using var qrCode = new PngByteQRCode(qrCodeData);

        // 20 pixels per QR module yields a crisp, high-resolution badge image
        byte[] qrCodeImageBytes = qrCode.GetGraphic(20);

        _logger.LogInformation(">>> [FaaS] Successfully generated QR badge for BookingId={BookingId}. Size: {Bytes} bytes.",
            bookingId, qrCodeImageBytes.Length);

        // 4. Return the raw image with the correct Content-Type header
        var response = req.CreateResponse(HttpStatusCode.OK);
        response.Headers.Add("Content-Type", "image/png");
        await response.Body.WriteAsync(qrCodeImageBytes);

        return response;
    }
}