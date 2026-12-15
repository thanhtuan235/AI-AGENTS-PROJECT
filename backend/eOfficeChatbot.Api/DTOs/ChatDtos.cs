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
        public int SessionId { get; set; }
        public string SenderRole { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string? Intent { get; set; }
        public string? RouterTier { get; set; }
        public string? AnswerStatus { get; set; }
        public string? TraceId { get; set; }
        public int? LatencyMs { get; set; }
        public List<MessageCitationInputDto>? Citations { get; set; }
        public List<MessageFaqSourceInputDto>? FaqSources { get; set; }
    }

    public class MessageCitationInputDto
    {
        public int ChunkId { get; set; }
        public string Label { get; set; } = string.Empty;
        public int Rank { get; set; }
        public double Score { get; set; }
    }

    public class MessageFaqSourceInputDto
    {
        public int FaqId { get; set; }
        public double Score { get; set; }
    }

    public record CreateInternalMessageResponse(int MessageId);
}