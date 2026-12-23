using System.Text.Json.Serialization;
namespace eOfficeChatbot.Api.DTOs
{
    // ---------- Phase 0: Feedback (FeedbackController) ----------

    public record SubmitFeedbackRequest(int SessionId, int MessageId, int Rating, string? Comment);

    public record FeedbackCreatedDto(int FeedbackId);

    // ---------- Shared Citation DTO (dùng cho C2 & A1) ----------

    public record CitationDto(
        string Label,
        int DocumentId,
        string Title,
        string Version,
        int ChunkIndex,
        string Snippet,
        string Url
    );

    // ---------- C1 & C2: Public Session & History ----------

    public record ChatSessionDto(
        int SessionId,
        string Title,
        DateTime LastActiveAt
    );

    public record ChatMessageHistoryDto(
        int MessageId,
        string SenderRole,
        string Content,
        string? Intent,
        string? AnswerStatus,
        List<CitationDto> Citations,
        DateTime CreatedAt
    );

    // ---------- I4: POST /internal/messages ----------

    public class CreateInternalMessageRequest
    {
        [JsonPropertyName("sessionId")]
        public int SessionId { get; set; }
        [JsonPropertyName("senderRole")]
        public string SenderRole { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string? Intent { get; set; }
        [JsonPropertyName("routerTier")]
        public string? RouterTier { get; set; }
        [JsonPropertyName("answerStatus")]
        public string? AnswerStatus { get; set; }
        [JsonPropertyName("traceId")]
        public string? TraceId { get; set; }
        [JsonPropertyName("latencyMs")]
        public int? LatencyMs { get; set; }
        public List<MessageCitationInputDto>? Citations { get; set; }
        [JsonPropertyName("faqSources")]
        public List<MessageFaqSourceInputDto>? FaqSources { get; set; }
    }

    public class MessageCitationInputDto
    {
        [JsonPropertyName("chunkId")]
        public int ChunkId { get; set; }
        public string Label { get; set; } = string.Empty;
        public int Rank { get; set; }
        public double Score { get; set; }
    }

    public class MessageFaqSourceInputDto
    {
        [JsonPropertyName("faqId")]
        public int FaqId { get; set; }
        public double Score { get; set; }
    }

    public record CreateInternalMessageResponse(int MessageId);
}