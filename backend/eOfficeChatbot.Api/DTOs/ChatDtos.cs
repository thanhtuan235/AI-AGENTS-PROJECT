using System.ComponentModel.DataAnnotations;
using System.Text.Json;

// JSON vào/ra dùng snake_case (cấu hình trong Program.cs): SessionId <-> "session_id"
namespace eOfficeChatbot.Api.DTOs
{
    // ---------- Vào ----------

    public class CreateSessionRequest
    {
        [MaxLength(200)]
        public string? Title { get; set; }
    }

    public class SaveMessageRequest
    {
        [Required(ErrorMessage = "Thiếu session_id.")]
        public int? SessionId { get; set; }

        [Required(ErrorMessage = "Thiếu role.")]
        public string Role { get; set; } = string.Empty;          // user | assistant

        [Required(ErrorMessage = "Nội dung tin nhắn không được để trống.")]
        [MaxLength(20000)]
        public string Content { get; set; } = string.Empty;

        [MaxLength(50)]  public string? Intent { get; set; }
        [MaxLength(20)]  public string? RouterTier { get; set; }
        /// <summary>Mảng nguồn (Phase 2). Null/không gửi = [].</summary>
        public JsonElement? Sources { get; set; }
        [MaxLength(64)]  public string? TraceId { get; set; }
    }

    public class SubmitFeedbackRequest
    {
        [Required] public int? SessionId { get; set; }
        [Required] public int? MessageId { get; set; }
        [Range(-1, 1)] public int Rating { get; set; }            // 1 | -1 (0 bị chặn ở controller)
        [MaxLength(1000)] public string? Comment { get; set; }
    }

    // ---------- Ra (nằm trong "data" của envelope) ----------

    public record SessionDto(int SessionId, string Title, DateTime CreatedAt, DateTime UpdatedAt);

    public record MessageDto(
        int MessageId,
        string Role,
        string Content,
        string? Intent,
        string? RouterTier,
        JsonElement Sources,
        string? TraceId,
        DateTime CreatedAt);

    public record MessageCreatedDto(int MessageId);

    public record FeedbackCreatedDto(int FeedbackId);
}
