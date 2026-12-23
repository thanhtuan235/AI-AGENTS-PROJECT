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
        public DbSet<KnowledgeDocument> KnowledgeDocuments => Set<KnowledgeDocument>();
        public DbSet<KnowledgeDocumentAccess> KnowledgeDocumentAccesses => Set<KnowledgeDocumentAccess>();
        public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();
        // Thêm vào danh sách DbSet trong ChatbotDbContext:
        public DbSet<MessageCitation> MessageCitations => Set<MessageCitation>();
        public DbSet<MessageFaqSource> MessageFaqSources => Set<MessageFaqSource>();

        protected override void OnModelCreating(ModelBuilder b)
        {
            base.OnModelCreating(b);

                b.Entity<ChatSession>(e =>
            {
                e.ToTable("ChatSessions");
                e.Property(x => x.Title).HasMaxLength(200).IsRequired();
                e.Property(x => x.ThreadId).HasMaxLength(64);
                e.Property(x => x.IsDeleted).HasDefaultValue(false);
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.Property(x => x.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasIndex(x => new { x.UserId, x.IsDeleted, x.UpdatedAt });
                e.HasIndex(x => x.ThreadId).IsUnique().HasFilter("[ThreadId] IS NOT NULL");
            });

            b.Entity<ChatMessage>(e =>
            {
                e.ToTable("ChatMessages", t =>
                    t.HasCheckConstraint("CK_ChatMessages_Role", "[Role] IN ('user','assistant')"));
                e.Property(x => x.Role).HasMaxLength(20).IsRequired();
                e.Property(x => x.Content).IsRequired();
                e.Property(x => x.Intent).HasMaxLength(50);
                e.Property(x => x.RouterTier).HasMaxLength(20);
                e.Property(x => x.AnswerStatus).HasMaxLength(30);
                e.Property(x => x.TraceId).HasMaxLength(64);
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasOne(x => x.Session)
                    .WithMany(s => s.Messages)
                    .HasForeignKey(x => x.SessionId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasIndex(x => new { x.SessionId, x.SeqNo }).IsUnique();
                e.HasIndex(x => new { x.SessionId, x.CreatedAt });
            });

            b.Entity<MessageCitation>(e =>
        {
            e.ToTable("MessageCitations");
            e.HasKey(x => new { x.MessageId, x.ChunkId });
            e.Property(x => x.CitationLabel).HasMaxLength(32).IsRequired();

            e.HasOne(x => x.Message)
                .WithMany(m => m.Citations)
                .HasForeignKey(x => x.MessageId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.Chunk)
                .WithMany()
                .HasForeignKey(x => x.ChunkId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasIndex(x => new { x.MessageId, x.Rank });
        });

        b.Entity<MessageFaqSource>(e =>
        {
            e.ToTable("MessageFaqSources");
            e.HasKey(x => new { x.MessageId, x.FaqId });

            e.HasOne(x => x.Message)
                .WithMany(m => m.FaqSources)
                .HasForeignKey(x => x.MessageId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasOne(x => x.Faq)
                .WithMany()
                .HasForeignKey(x => x.FaqId)
                .OnDelete(DeleteBehavior.Restrict);
        });

            b.Entity<Feedback>(e =>
            {
                e.ToTable("Feedbacks", t =>
                    t.HasCheckConstraint("CK_Feedbacks_Rating", "[Rating] IN (-1, 1)"));
                e.Property(x => x.Comment).HasMaxLength(1000);
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasOne(x => x.Session).WithMany().HasForeignKey(x => x.SessionId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasOne(x => x.Message).WithMany().HasForeignKey(x => x.MessageId)
                    .OnDelete(DeleteBehavior.Restrict);
                e.HasIndex(x => new { x.MessageId, x.UserId }).IsUnique();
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
                e.Property(x => x.Answer).IsRequired();
                e.Property(x => x.Topic).HasMaxLength(100);
                e.Property(x => x.Status).HasMaxLength(20).IsRequired();
                e.Property(x => x.AccessLevel).HasMaxLength(20).IsRequired();
                e.Property(x => x.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.Property(x => x.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasIndex(x => new { x.Status, x.Topic });
                e.HasIndex(x => x.Question).IsUnique();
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
                    t.HasCheckConstraint("CK_KnowledgeDocuments_IndexStatus",
                        "[IndexStatus] IN ('Pending','Indexing','Indexed','Failed')");
                    t.HasCheckConstraint("CK_KnowledgeDocuments_AccessLevel",
                        "[AccessLevel] IN ('Public','Internal','Department','Restricted')");
                });
                e.Property(x => x.DocumentCode).HasMaxLength(50);
                e.Property(x => x.Title).HasMaxLength(300).IsRequired();
                e.Property(x => x.DocumentType).HasMaxLength(100);
                e.Property(x => x.Category).HasMaxLength(100);
                e.Property(x => x.Version).HasMaxLength(20).IsRequired();
                e.Property(x => x.IssuingUnit).HasMaxLength(200);
                e.Property(x => x.AccessLevel).HasMaxLength(20).IsRequired();
                e.Property(x => x.SourceUrl).HasMaxLength(500);
                e.Property(x => x.IndexStatus).HasMaxLength(20).IsRequired();
                e.Property(x => x.IndexError).HasMaxLength(1000);
                e.Property(x => x.LastSyncedAt).HasDefaultValueSql("SYSUTCDATETIME()");
                e.HasIndex(x => new { x.SourceDocumentId, x.Version }).IsUnique();
            });

            b.Entity<KnowledgeDocumentAccess>(e =>
            {
                e.ToTable("KnowledgeDocumentAccesses", t =>
                    t.HasCheckConstraint("CK_KnowledgeDocumentAccesses_ScopeType", "[ScopeType] IN ('Role','Department')"));
                e.Property(x => x.ScopeType).HasMaxLength(20).IsRequired();
                e.Property(x => x.ScopeValue).HasMaxLength(100).IsRequired();
                e.HasOne(x => x.KnowledgeDocument)
                    .WithMany(d => d.AccessScopes)
                    .HasForeignKey(x => x.KnowledgeDocId)
                    .OnDelete(DeleteBehavior.Cascade);
                e.HasIndex(x => new { x.KnowledgeDocId, x.ScopeType, x.ScopeValue }).IsUnique();
            });

            b.Entity<DocumentChunk>(e =>
            {
                e.ToTable("DocumentChunks");
                e.Property(x => x.Content).IsRequired();
                e.Property(x => x.DocVersion).HasMaxLength(20).IsRequired();
                e.Property(x => x.AccessLevel).HasMaxLength(20).IsRequired();
                e.Property(x => x.RoleScope).HasMaxLength(500);
                e.Property(x => x.DepartmentScope).HasMaxLength(500);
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