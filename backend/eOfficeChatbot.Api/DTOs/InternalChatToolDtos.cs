using System.Text.Json.Serialization;

namespace eOfficeChatbot.Api.DTOs
{
    // Ứng dụng đọc JSON vào theo snake_case (Program.cs), còn contract /internal/* là camelCase
    // -> mọi trường nhiều từ phải gắn JsonPropertyName.

    // ---------- I1: POST /internal/sessions ----------
    public class CreateInternalSessionRequest
    {
        public string? Title { get; set; }
    }

    public record CreateInternalSessionResponse(int SessionId, string ThreadId);

    // ---------- I2: POST /internal/faq/match ----------
    public class FaqMatchRequest
    {
        public float[] Embedding { get; set; } = Array.Empty<float>();

        [JsonPropertyName("topK")]
        public int? TopK { get; set; }
    }

    public record FaqMatchItem(int FaqId, string Question, string Answer, double Score);

    // ---------- I3: POST /internal/tools/search-documents ----------
    public class SearchDocumentsRequest
    {
        public string Query { get; set; } = string.Empty;
        public float[] Embedding { get; set; } = Array.Empty<float>();

        [JsonPropertyName("topK")]
        public int? TopK { get; set; }

        public SearchDocumentsFilters? Filters { get; set; }
    }

    public class SearchDocumentsFilters
    {
        public string? Category { get; set; }

        [JsonPropertyName("fromDate")]
        public DateTime? FromDate { get; set; }
    }

    public record SearchDocumentItem(
        int ChunkId, int DocumentId, string Title, string Version,
        int ChunkIndex, string Content, double Score, string? Url);
}
