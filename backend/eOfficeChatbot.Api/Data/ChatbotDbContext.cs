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
        public DbSet<FaqVariant> FaqVariants => Set<FaqVariant>();

        // Kho tri thức (BE-01: I5, I6, I7). Cột Embedding VECTOR(1024) tạo bằng SQL trong migration,
        // không map vào EF – đọc/ghi qua T-SQL (CAST(... AS VECTOR(1024))).
        public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();
        public DbSet<KnowledgeDocumentAccess> KnowledgeDocumentAccesses => Set<KnowledgeDocumentAccess>();
        public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();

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
                    t.HasCheckConstraint("CK_Faqs_Status", "[Status] IN ('Draft','Active','Approved','Inactive')");
                    t.HasCheckConstraint("CK_Faqs_AccessLevel", "[AccessLevel] IN ('Public','Internal','Department','Restricted')");
                });
                e.Property(x => x.Question).HasMaxLength(500).IsRequired();
                e.Property(x => x.VariantsJson).IsRequired();
                e.Property(x => x.TagsJson).IsRequired().HasDefaultValue("[]");
                e.Property(x => x.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.Property(x => x.Answer).IsRequired();
                e.Property(x => x.Topic).HasMaxLength(100);
                e.Property(x => x.Status).HasMaxLength(20).IsRequired();
                e.Property(x => x.AccessLevel).HasMaxLength(20).IsRequired();
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasIndex(x => new { x.Status, x.Topic });
                e.HasIndex(x => x.Question).IsUnique();          // I7: trùng câu hỏi chuẩn thì cập nhật
            });

            b.Entity<FaqVariant>(e =>
            {
                e.ToTable("FaqVariants");
                e.Property(x => x.QuestionText).HasMaxLength(500).IsRequired();
                e.HasOne(x => x.Faq)
                    .WithMany(f => f.Variants)
                    .HasForeignKey(x => x.FaqId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasIndex(x => new { x.FaqId, x.VariantNo }).IsUnique();
            });

            b.Entity<KnowledgeDocument>(e =>
            {
                e.ToTable("KnowledgeDocuments", t =>
                {
                    t.HasCheckConstraint("CK_KnowledgeDocuments_AccessLevel",
                        "[AccessLevel] IN ('Public','Internal','Department','Restricted')");
                    t.HasCheckConstraint("CK_KnowledgeDocuments_IndexStatus",
                        "[IndexStatus] IN ('Pending','Indexing','Indexed','Failed')");
                });
                e.HasKey(x => x.KnowledgeDocId);
                e.Property(x => x.LastSyncedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasIndex(x => new { x.SourceDocumentId, x.Version }).IsUnique();
            });

            b.Entity<KnowledgeDocumentAccess>(e =>
            {
                e.ToTable("KnowledgeDocumentAccesses", t =>
                    t.HasCheckConstraint("CK_KnowledgeDocumentAccesses_ScopeType", "[ScopeType] IN ('Role','Department')"));
                e.HasOne(x => x.KnowledgeDocument)
                    .WithMany(d => d.AccessScopes)
                    .HasForeignKey(x => x.KnowledgeDocId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasIndex(x => new { x.KnowledgeDocId, x.ScopeType, x.ScopeValue }).IsUnique();
            });

            b.Entity<DocumentChunk>(e =>
            {
                e.ToTable("DocumentChunks");
                e.HasKey(x => x.ChunkId);
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasOne(x => x.KnowledgeDocument)
                    .WithMany(d => d.Chunks)
                    .HasForeignKey(x => x.KnowledgeDocId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasIndex(x => new { x.KnowledgeDocId, x.ChunkIndex }).IsUnique();
                e.HasIndex(x => new { x.IsActive, x.AccessLevel });
            });
        }
    }
}
