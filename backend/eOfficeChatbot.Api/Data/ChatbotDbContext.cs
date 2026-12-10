using eOfficeChatbot.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace eOfficeChatbot.Api.Data
{
    public class ChatbotDbContext : DbContext
    {
        public ChatbotDbContext(DbContextOptions<ChatbotDbContext> options) : base(options) { }

        public DbSet<ChatSession> ChatSessions => Set<ChatSession>();
        public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
        public DbSet<Feedback> Feedbacks => Set<Feedback>();
        public DbSet<Faq> Faqs => Set<Faq>();

        protected override void OnModelCreating(ModelBuilder b)
        {
            base.OnModelCreating(b);

            b.Entity<ChatSession>(e =>
            {
                e.ToTable("ChatSessions");
                e.Property(x => x.Title).HasMaxLength(200).IsRequired();
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.Property(x => x.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasIndex(x => new { x.UserId, x.UpdatedAt });
            });

            b.Entity<ChatMessage>(e =>
            {
                e.ToTable("ChatMessages", t =>
                    t.HasCheckConstraint("CK_ChatMessages_Role", "[Role] IN ('user','assistant')"));
                e.Property(x => x.Role).HasMaxLength(20).IsRequired();
                e.Property(x => x.Content).IsRequired();                 // nvarchar(max)
                e.Property(x => x.Intent).HasMaxLength(50);
                e.Property(x => x.RouterTier).HasMaxLength(20);
                e.Property(x => x.TraceId).HasMaxLength(64);
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasOne(x => x.Session)
                    .WithMany(s => s.Messages)
                    .HasForeignKey(x => x.SessionId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasIndex(x => new { x.SessionId, x.CreatedAt });
            });

            b.Entity<Feedback>(e =>
            {
                e.ToTable("Feedbacks", t =>
                    t.HasCheckConstraint("CK_Feedbacks_Rating", "[Rating] IN (-1, 1)"));
                e.Property(x => x.Comment).HasMaxLength(1000);
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                // Restrict cả 2 phía để tránh lỗi "multiple cascade paths" của SQL Server
                e.HasOne(x => x.Session).WithMany().HasForeignKey(x => x.SessionId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Message).WithMany().HasForeignKey(x => x.MessageId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(x => new { x.MessageId, x.UserId }).IsUnique();   // mỗi người 1 đánh giá / tin
            });

            b.Entity<Faq>(e =>
            {
                e.ToTable("Faqs", t =>
                {
                    t.HasCheckConstraint("CK_Faqs_Status", "[Status] IN ('Draft','Active','Inactive')");
                    t.HasCheckConstraint("CK_Faqs_AccessLevel", "[AccessLevel] IN ('Public','Internal','Restricted')");
                });
                e.Property(x => x.Question).HasMaxLength(500).IsRequired();
                e.Property(x => x.VariantsJson).IsRequired();
                e.Property(x => x.Answer).IsRequired();
                e.Property(x => x.Topic).HasMaxLength(100);
                e.Property(x => x.Status).HasMaxLength(20).IsRequired();
                e.Property(x => x.AccessLevel).HasMaxLength(20).IsRequired();
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasIndex(x => new { x.Status, x.Topic });
            });
        }
    }
}
