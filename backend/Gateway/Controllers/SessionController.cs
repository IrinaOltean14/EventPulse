using Gateway.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SessionsController : ControllerBase
    {
        private readonly AuthDbContext _dbContext;

        public SessionsController(AuthDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        /// <summary>
        /// Public endpoint: Returns all upcoming conference sessions.
        /// Used by Micro Frontend #1 to display the schedule and booking options.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetAllSessions()
        {
            var sessions = await _dbContext.Sessions
                .AsNoTracking()
                .OrderBy(s => s.StartTimeUtc)
                .ToListAsync();

            return Ok(sessions);
        }

        /// <summary>
        /// Public endpoint: Returns details for a single session.
        /// </summary>
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetSessionById(int id)
        {
            var session = await _dbContext.Sessions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == id);

            if (session == null)
            {
                return NotFound(new { message = $"Session with ID {id} was not found." });
            }

            return Ok(session);
        }

        [HttpGet("sessions")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAllSessionsForAdmin()
        {
            var sessions = await _dbContext.Sessions
                .AsNoTracking()
                .Select(s => new
                {
                    s.Id,
                    s.Title,
                    s.Speaker,
                    s.Room,
                    s.Price,
                    RemainingSeats = s.Capacity,
                    s.StartTimeUtc
                })
                .ToListAsync();

            return Ok(sessions);
        }
    }
}
