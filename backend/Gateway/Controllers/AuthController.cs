using Gateway.Data;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace Gateway.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly AuthDbContext _dbContext;
        private readonly IConfiguration _config;
        private readonly ILogger<AuthController> _logger;

        public AuthController(
            AuthDbContext dbContext,
            IConfiguration config,
            ILogger<AuthController> logger)
        {
            _dbContext = dbContext;
            _config = config;
            _logger = logger;
        }

        /// <summary>
        /// Register a new user into the database with a salted & hashed password.
        /// </summary>
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new { message = "Email and Password are required." });
            }

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();

            // 1. Ensure user does not already exist
            var exists = await _dbContext.Users.AnyAsync(u => u.Email == normalizedEmail);
            if (exists)
            {
                return Conflict(new { message = "An account with this email already exists." });
            }

            // 2. Hash password with BCrypt 
            var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

            var newUser = new User
            {
                Id = Guid.NewGuid(),
                FullName = request.FullName.Trim(),
                Email = normalizedEmail,
                PasswordHash = passwordHash,
                Role = "Attendee",
                CreatedAtUtc = DateTime.UtcNow
            };

            _dbContext.Users.Add(newUser);
            await _dbContext.SaveChangesAsync();

            _logger.LogInformation("New user registered: {Email} (ID: {Id})", newUser.Email, newUser.Id);

            // 3. Automatically issue token upon registration
            var token = GenerateJwtToken(newUser);
            return CreatedAtAction(nameof(Login), new
            {
                token,
                userId = newUser.Id,
                fullName = newUser.FullName,
                email = newUser.Email,
                role = newUser.Role
            });
        }

        /// <summary>
        /// Validates credentials against SQLite database and returns a signed JWT.
        /// </summary>
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new { message = "Email and password must be provided." });
            }

            var normalizedEmail = request.Email.Trim().ToLowerInvariant();

            // 1. Fetch user by email
            var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
            if (user == null)
            {
                // Same error message for missing user or bad password to avoid user enumeration
                return Unauthorized(new { message = "Invalid email or password." });
            }

            // 2. Verify hashed password with BCrypt
            bool isPasswordValid = BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash);
            if (!isPasswordValid)
            {
                _logger.LogWarning("Failed login attempt for {Email}", request.Email);
                return Unauthorized(new { message = "Invalid email or password." });
            }

            // 3. Issue JWT Token
            var token = GenerateJwtToken(user);
            _logger.LogInformation("User logged in successfully: {Email}", user.Email);

            return Ok(new
            {
                token,
                userId = user.Id,
                fullName = user.FullName,
                email = user.Email,
                role = user.Role,
                expiresInSeconds = 14400
            });
        }

        private string GenerateJwtToken(User user)
        {
            var jwtSection = _config.GetSection("Jwt");
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSection["Key"]!));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            var token = new JwtSecurityToken(
                issuer: jwtSection["Issuer"],
                audience: jwtSection["Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddHours(4),
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }

    public record RegisterRequest(string FullName, string Email, string Password);
    public record LoginRequest(string Email, string Password);
}
