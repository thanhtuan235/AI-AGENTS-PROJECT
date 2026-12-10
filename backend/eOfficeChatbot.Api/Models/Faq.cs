namespace eOfficeChatbot.Api.Models
{
    /// <summary>Kho FAQ cho Phase 1. Cột Embedding VECTOR(1024) KHÔNG khai báo ở đây:
    /// AI tạo bằng infra/sql/chatbotdb_vector.sql (A6) vì EF Core chưa map kiểu VECTOR.</summary>
    public class Faq
    {
        public int Id { get; set; }
        public string Question { get; set; } = string.Empty;
        /// <summary>Mảng JSON các cách hỏi khác, vd. ["xin nghỉ phép thế nào", "..."].</summary>
        public string VariantsJson { get; set; } = "[]";
        public string Answer { get; set; } = string.Empty;
        public string? Topic { get; set; }
        public string Status { get; set; } = "Draft";          // Draft | Active | Inactive
        public int Version { get; set; } = 1;
        public string AccessLevel { get; set; } = "Public";    // Public | Internal | Restricted (khớp Documents bên eOffice Mock)
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
