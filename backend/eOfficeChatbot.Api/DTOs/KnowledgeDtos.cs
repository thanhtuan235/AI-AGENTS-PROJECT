using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;

namespace eOfficeChatbot.Api.DTOs
{
    // ---------- I5: POST /internal/knowledge/chunks ----------

    public class UpsertKnowledgeChunksRequest
    {
        [JsonPropertyName("documentId")]
        public int DocumentId { get; set; }
        public string Version { get; set; } = string.Empty;
        public KnowledgeMetadataDto? Metadata { get; set; }
        public KnowledgeAccessDto? Access { get; set; }
        public List<KnowledgeChunkInputDto> Chunks { get; set; } = new();
    }

    public class KnowledgeMetadataDto
    {
        [JsonPropertyName("documentCode")]
        public string? DocumentCode { get; set; }
        public string Title { get; set; } = string.Empty;
        [JsonPropertyName("documentType")]
        public string? DocumentType { get; set; }
        public string? Category { get; set; }
        [JsonPropertyName("effectiveDate")]
        public DateTime? EffectiveDate { get; set; }
        [JsonPropertyName("expiryDate")]
        public DateTime? ExpiryDate { get; set; }
        [JsonPropertyName("issuingUnit")]
        public string? IssuingUnit { get; set; }
        [JsonPropertyName("accessLevel")]
        public string? AccessLevel { get; set; }
        [JsonPropertyName("sourceUrl")]
        public string? SourceUrl { get; set; }
    }

    public class KnowledgeAccessDto
    {
        public List<string> Roles { get; set; } = new();
        public List<string> Departments { get; set; } = new();
    }

    public class KnowledgeChunkInputDto
    {
        [JsonPropertyName("chunkIndex")]
        public int ChunkIndex { get; set; }
        public string Content { get; set; } = string.Empty;
        public float[] Embedding { get; set; } = Array.Empty<float>();
        [JsonPropertyName("tokenCount")]
        public int TokenCount { get; set; }
    }

    public record UpsertKnowledgeChunksResponse(
        int KnowledgeDocId,
        int ChunkCount,
        string IndexStatus
    );

    // ---------- I6: PATCH /internal/knowledge/{documentId}/status ----------

    public class UpdateKnowledgeStatusRequest
    {
        public string Version { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty; // Indexing | Failed
        public string? Error { get; set; }
    }

    public record UpdateKnowledgeStatusResponse(
        int KnowledgeDocId,
        string IndexStatus
    );

    // ---------- I7: POST /internal/faqs/import ----------

    public class ImportFaqsRequest
    {
        public List<FaqImportItemDto> Items { get; set; } = new();
    }

    public class FaqImportItemDto
    {
        public string Question { get; set; } = string.Empty;
        public string Answer { get; set; } = string.Empty;
        public string? Topic { get; set; }
        public List<string>? Tags { get; set; }
        [JsonPropertyName("accessLevel")]
        public string? AccessLevel { get; set; }
        public float[] Embedding { get; set; } = Array.Empty<float>();
        public List<FaqVariantInputDto>? Variants { get; set; }
    }

    public class FaqVariantInputDto
    {
        public string Text { get; set; } = string.Empty;
        public float[] Embedding { get; set; } = Array.Empty<float>();
    }

    public record ImportFaqsResponse(
        int Created,
        int Updated
    );

    // ---------- Helper kiểm tra & chuẩn hóa Vector(1024) ----------

    public static class VectorHelper
    {
        public const int ExpectedDimensions = 1024;

        private static readonly HashSet<string> ValidAccessLevels = new(StringComparer.OrdinalIgnoreCase)
        {
            "Public", "Internal", "Department", "Restricted"
        };

        public static bool IsValidVector(float[]? vector, out string? error)
        {
            if (vector == null || vector.Length != ExpectedDimensions)
            {
                error = $"Vector embedding phải có đúng {ExpectedDimensions} chiều (nhận {vector?.Length ?? 0}).";
                return false;
            }

            for (var i = 0; i < vector.Length; i++)
            {
                if (float.IsNaN(vector[i]) || float.IsInfinity(vector[i]))
                {
                    error = $"Vector embedding chứa giá trị không hợp lệ (NaN/Infinity) tại phần tử [{i}].";
                    return false;
                }
            }

            error = null;
            return true;
        }

        public static string ToSqlVectorJson(float[] vector)
        {
            var sb = new StringBuilder(vector.Length * 12);
            sb.Append('[');
            for (var i = 0; i < vector.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(vector[i].ToString("G9", CultureInfo.InvariantCulture));
            }
            sb.Append(']');
            return sb.ToString();
        }

        public static bool TryNormalizeAccessLevel(string? raw, out string normalized)
        {
            var val = string.IsNullOrWhiteSpace(raw) ? "Internal" : raw.Trim();
            if (!ValidAccessLevels.Contains(val))
            {
                normalized = string.Empty;
                return false;
            }

            normalized = char.ToUpperInvariant(val[0]) + val[1..].ToLowerInvariant();
            return true;
        }
    }
}