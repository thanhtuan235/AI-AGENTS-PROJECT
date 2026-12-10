namespace eOfficeChatbot.Api.Models
{
    public class Feedback
    {
        public int Id { get; set; }
        public int SessionId { get; set; }
        public int MessageId { get; set; }
        /// <summary>Người gửi đánh giá (claim "sub").</summary>
        public int UserId { get; set; }
        public int Rating { get; set; }            // 1 (Like) | -1 (Dislike)
        public string? Comment { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ChatSession? Session { get; set; }
        public ChatMessage? Message { get; set; }
    }
}
