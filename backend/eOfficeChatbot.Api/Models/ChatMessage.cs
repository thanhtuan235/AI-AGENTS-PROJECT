using System.ComponentModel.DataAnnotations;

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
        public int SeqNo { get; set; }
        public string Role { get; set; } = MessageRoles.User;   // user | assistant
        public string Content { get; set; } = string.Empty;
        public string? Intent { get; set; }                     // greeting | faq | rag | other
        public string? RouterTier { get; set; }                 // rule | semantic | llm
        public string? AnswerStatus { get; set; }               // Answered | FaqDirect | FaqSynthesized | Insufficient | Refused | Error
        public string? TraceId { get; set; }
        public int? LatencyMs { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ChatSession? Session { get; set; }
        public ICollection<MessageCitation> Citations { get; set; } = new List<MessageCitation>();
        public ICollection<MessageFaqSource> FaqSources { get; set; } = new List<MessageFaqSource>();
    }

    public class MessageCitation
    {
        public int MessageId { get; set; }
        public ChatMessage? Message { get; set; }

        public int ChunkId { get; set; }
        public DocumentChunk? Chunk { get; set; }

        [Required, MaxLength(32)]
        public string CitationLabel { get; set; } = string.Empty; // vd: "[1]"

        public int Rank { get; set; }

        public double Score { get; set; }
    }

    public class MessageFaqSource
    {
        public int MessageId { get; set; }
        public ChatMessage? Message { get; set; }

        public int FaqId { get; set; }
        public Faq? Faq { get; set; }

        public double MatchScore { get; set; }
    }
}