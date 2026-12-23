namespace eOfficeChatbot.Api.Models
{
    public class ChatSession
    {
        public int Id { get; set; }
        /// <summary>Id người dùng bên eOffice (claim "sub"). Chỉ là số tham chiếu, không FK sang DB khác.</summary>
        public int UserId { get; set; }
        public string Title { get; set; } = "Cuộc trò chuyện mới";
        public string? ThreadId { get; set; }
        public bool IsDeleted { get; set; } = false;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        /// <summary>Cập nhật mỗi khi có tin mới, để sắp xếp danh sách phiên.</summary>
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
    }
}