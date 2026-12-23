using System.ComponentModel.DataAnnotations;

namespace eOfficeChatbot.Api.Models
{
    public class KnowledgeDocument
    {
        [Key]
        public int KnowledgeDocId { get; set; }

        /// <summary>Tham chiếu logic tới DocumentID bên eOfficeDB.</summary>
        public int SourceDocumentId { get; set; }

        [MaxLength(50)]
        public string DocumentCode { get; set; } = string.Empty;

        [Required, MaxLength(300)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(100)]
        public string DocumentType { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Category { get; set; } = string.Empty;

        [Required, MaxLength(20)]
        public string Version { get; set; } = "1.0";

        public DateTime? EffectiveDate { get; set; }

        public DateTime? ExpiryDate { get; set; }

        [MaxLength(200)]
        public string? IssuingUnit { get; set; }

        [Required, MaxLength(20)]
        public string AccessLevel { get; set; } = "Internal"; // Public | Internal | Department | Restricted

        [MaxLength(500)]
        public string? SourceUrl { get; set; }

        [Required, MaxLength(20)]
        public string IndexStatus { get; set; } = "Pending"; // Pending | Indexing | Indexed | Failed

        [MaxLength(1000)]
        public string? IndexError { get; set; }

        public int ChunkCount { get; set; }

        public DateTime? LastIndexedAt { get; set; }

        public DateTime LastSyncedAt { get; set; } = DateTime.UtcNow;

        public ICollection<KnowledgeDocumentAccess> AccessScopes { get; set; } = new List<KnowledgeDocumentAccess>();
        public ICollection<DocumentChunk> Chunks { get; set; } = new List<DocumentChunk>();
    }

    public class KnowledgeDocumentAccess
    {
        [Key]
        public int Id { get; set; }

        public int KnowledgeDocId { get; set; }
        public KnowledgeDocument? KnowledgeDocument { get; set; }

        [Required, MaxLength(20)]
        public string ScopeType { get; set; } = string.Empty; // Role | Department

        [Required, MaxLength(100)]
        public string ScopeValue { get; set; } = string.Empty;
    }

    /// <summary>Cột Embedding VECTOR(1024) tạo và cập nhật bằng T-SQL CAST(@vec AS VECTOR(1024)).</summary>
    public class DocumentChunk
    {
        [Key]
        public int ChunkId { get; set; }

        public int KnowledgeDocId { get; set; }
        public KnowledgeDocument? KnowledgeDocument { get; set; }

        public int ChunkIndex { get; set; }

        [Required]
        public string Content { get; set; } = string.Empty;

        public int TokenCount { get; set; }

        [Required, MaxLength(20)]
        public string DocVersion { get; set; } = "1.0";

        [Required, MaxLength(20)]
        public string AccessLevel { get; set; } = "Internal";

        [MaxLength(500)]
        public string? RoleScope { get; set; }

        [MaxLength(500)]
        public string? DepartmentScope { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}