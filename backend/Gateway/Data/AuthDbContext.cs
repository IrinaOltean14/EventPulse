using Microsoft.EntityFrameworkCore;

namespace Gateway.Data
{
    public class AuthDbContext : DbContext
    {
        public DbSet<User> Users => Set<User>();
        public DbSet<ConferenceSession> Sessions => Set<ConferenceSession>();

        public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<User>(entity =>
            {
                entity.HasKey(u => u.Id);
                entity.HasIndex(u => u.Email).IsUnique(); // Emails must be unique
                entity.Property(u => u.Email).IsRequired().HasMaxLength(256);
                entity.Property(u => u.FullName).IsRequired().HasMaxLength(128);
                entity.Property(u => u.PasswordHash).IsRequired();
            });
        }
    }
}
