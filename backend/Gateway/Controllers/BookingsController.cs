using Confluent.Kafka;
using Contracts;
using Gateway.Data;
using Gateway.Hubs;
using MassTransit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;

namespace Gateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class BookingsController : ControllerBase
    {
        private readonly IPublishEndpoint _rabbitPublishEndpoint;
        private readonly IProducer<string, string> _kafkaProducer;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IConfiguration _config;
        private readonly ILogger<BookingsController> _logger;
        private readonly AuthDbContext _authDbContext;
        private readonly IHubContext<NotificationHub> _hubContext;

        public BookingsController(
            IPublishEndpoint rabbitPublishEndpoint,
            IProducer<string, string> kafkaProducer,
            IHttpClientFactory httpClientFactory,
            IConfiguration config,
            ILogger<BookingsController> logger,
            AuthDbContext authDbContext,
            IHubContext<NotificationHub> hubContext)
        {
            _rabbitPublishEndpoint = rabbitPublishEndpoint;
            _kafkaProducer = kafkaProducer;
            _httpClientFactory = httpClientFactory;
            _config = config;
            _logger = logger;
            _authDbContext = authDbContext;
            _hubContext = hubContext;
        }

        /// <summary>
        /// Secured REST endpoint: Requires a valid JWT in the Authorization header.
        /// Publishes to RabbitMQ and Kafka.
        /// </summary>
        [HttpPost]
        [Authorize]
        public async Task<IActionResult> CreateBooking([FromBody] CreateBookingDto dto)
        {
            var userEmail = User.FindFirstValue(ClaimTypes.Email)
                            ?? User.FindFirstValue(JwtRegisteredClaimNames.Email);
            var userName = User.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrWhiteSpace(userEmail) || string.IsNullOrWhiteSpace(userName))
            {
                return Unauthorized(new { message = "The authenticated user profile is incomplete." });
            }

            var session = await _authDbContext.Sessions.FirstOrDefaultAsync(s => s.Id == dto.SessionId);
            if (session == null)
                return NotFound(new { message = "Session not found." });

            if (session.Capacity <= 0)
                return Conflict(new { message = $"Session '{session.Title}' is completely sold out!" });

            var bookingId = Guid.NewGuid();

            // 1. Dispatch Command to RabbitMQ (TicketWorker will do the real processing)
            var command = new ProcessTicketBookingCommand(
                bookingId,
                userEmail,
                userName,
                dto.SessionId,
                session.Title,
                dto.Amount,
                DateTime.UtcNow
            );
            await _rabbitPublishEndpoint.Publish(command);

            // 2. Publish Event to Kafka
            var streamEvent = new SeatReservedEvent(
                bookingId,
                dto.SessionId,
                session.Title,
                userEmail,
                DateTime.UtcNow
            );
            await _kafkaProducer.ProduceAsync("ticket-reserved-events", new Message<string, string>
            {
                Key = dto.SessionId.ToString(),
                Value = JsonSerializer.Serialize(streamEvent)
            });

            // DO NOT decrement capacity here!
            return Accepted(new
            {
                BookingId = bookingId,
                Status = "Pending",
                Message = "Booking request submitted. Processing ticket..."
            });
        }

        /// <summary>
        /// Calls Microservice #3 (FaaS) to retrieve the attendee's badge image.
        /// </summary>
        [HttpGet("{bookingId}/badge")]
        [Authorize]
        public async Task<IActionResult> GetBadge(Guid bookingId, [FromQuery] string name, [FromQuery] string session)
        {
            var faasBaseUrl = _config["Services:BadgeFunctionUrl"]
                              ?? "http://localhost:7048/api/badges/generate";

            var client = _httpClientFactory.CreateClient();
            var targetUrl = $"{faasBaseUrl}?bookingId={bookingId}&name={Uri.EscapeDataString(name)}&session={Uri.EscapeDataString(session)}";

            _logger.LogInformation(">>> [API Gateway] Calling FaaS badge generator at {Url}", targetUrl);

            try
            {
                var response = await client.GetAsync(targetUrl);
                if (!response.IsSuccessStatusCode)
                {
                    return StatusCode((int)response.StatusCode, "Failed to generate badge from FaaS.");
                }

                var imageBytes = await response.Content.ReadAsByteArrayAsync();
                return File(imageBytes, "image/png");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error connecting to Badge FaaS.");
                return StatusCode(502, "FaaS service unavailable.");
            }
        }
    }

    public class CreateBookingDto
    {
        public string AttendeeName { get; set; } = string.Empty;
        public string AttendeeEmail { get; set; } = string.Empty;
        public int SessionId { get; set; }
        public string SessionName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
    }
}
