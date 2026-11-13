using Microsoft.EntityFrameworkCore;

namespace AnalyticsWorker.Data
{
    public class AnalyticsDbContext : DbContext
    {
        public DbSet<SessionStat> SessionStats => Set<SessionStat>();
        public DbSet<StreamEventAuditLog> AuditLogs => Set<StreamEventAuditLog>();

        public AnalyticsDbContext(DbContextOptions<AnalyticsDbContext> options)
            : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<SessionStat>(entity =>
            {
                entity.HasKey(e => e.SessionId);
                entity.Property(e => e.SessionId).ValueGeneratedNever();
            });

            modelBuilder.Entity<StreamEventAuditLog>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.HasIndex(e => e.BookingId);
            });
        }
    }
}
