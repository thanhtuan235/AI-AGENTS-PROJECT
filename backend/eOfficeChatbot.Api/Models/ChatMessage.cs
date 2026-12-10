namespace eOfficeChatbot.Api.Models
{
    public static class MessageRoles
    {
        public const string User = "user";
        public const string Assistant = "assistant";
        public static bool IsValid(string? role) => role is User or Assistant;
    }

    public class ChatMessage
    {
        public int Id { get; set; }
        public int SessionId { get; set; }
        public string Role { get; set; } = MessageRoles.User;   // user | assistant
        public string Content { get; set; } = string.Empty;
        public string? Intent { get; set; }
        /// <summary>Tầng router đã trả lời (Phase 1). Phase 0 luôn null.</summary>
        public string? RouterTier { get; set; }
        /// <summary>Mảng nguồn trích dẫn dạng JSON (Phase 2 RAG). Phase 0 là "[]" hoặc null.</summary>
        public string? SourcesJson { get; set; }
        /// <summary>trace_id của Langfuse để mở lại trace tương ứng.</summary>
        public string? TraceId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ChatSession? Session { get; set; }
    }
}
