using System.ComponentModel.DataAnnotations;

namespace eOfficeChatbot.Api.Models
{
    /// <summary>Kho FAQ. Cột Embedding VECTOR(1024) trên Faqs và FaqVariants cập nhật qua T-SQL.</summary>
    public class Faq
    {
        public int Id { get; set; }
        public string Question { get; set; } = string.Empty;
        public string VariantsJson { get; set; } = "[]";
        public string TagsJson { get; set; } = "[]";
        public string Answer { get; set; } = string.Empty;
        public string? Topic { get; set; }
        public string Status { get; set; } = "Approved";        // Draft | Active | Approved | Inactive
        public int Version { get; set; } = 1;
        public string AccessLevel { get; set; } = "Public";      // Public | Internal | Department | Restricted
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<FaqVariant> Variants { get; set; } = new List<FaqVariant>();
    }

    public class FaqVariant
    {
        [Key]
        public int Id { get; set; }

        public int FaqId { get; set; }
        public Faq? Faq { get; set; }

        public int VariantNo { get; set; }

        [Required, MaxLength(500)]
        public string QuestionText { get; set; } = string.Empty;
    }
}