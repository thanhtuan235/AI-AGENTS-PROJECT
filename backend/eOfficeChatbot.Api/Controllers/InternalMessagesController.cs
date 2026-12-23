using System.Text.Json;
using eOfficeChatbot.Api.Auth;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.Data;
using eOfficeChatbot.Api.DTOs;
using eOfficeChatbot.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace eOfficeChatbot.Api.Controllers
{
    /// <summary>I4 – Lưu tin nhắn và nguồn trích dẫn vào MessageCitation (X-Service-Key + User JWT).</summary>
    [ApiController]
    [ServiceKeyAuth]
    [CamelCaseJson]
    [Route("internal/messages")]
    public class InternalMessagesController : ControllerBase
    {
        private static readonly JsonSerializerOptions CamelJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly HashSet<string> ValidIntents = new(StringComparer.OrdinalIgnoreCase)
        {
            "greeting", "faq", "rag", "other"
        };

        private static readonly HashSet<string> ValidRouterTiers = new(StringComparer.OrdinalIgnoreCase)
        {
            "rule", "semantic", "llm"
        };

        private static readonly HashSet<string> ValidAnswerStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            "Answered", "FaqDirect", "FaqSynthesized", "Insufficient", "Refused", "Error"
        };

        private readonly ChatbotDbContext _db;
        private readonly ICurrentUser _currentUser;

        public InternalMessagesController(ChatbotDbContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        // I4: POST /internal/messages
        [HttpPost]
        public async Task<IActionResult> CreateMessage(
            [FromBody] CreateInternalMessageRequest req,
            CancellationToken ct = default)
        {
            if (req == null || req.SessionId <= 0)
                return CamelError(400, ErrorCodes.ValidationError, "sessionId không hợp lệ.");

            var senderRole = req.SenderRole?.Trim().ToLowerInvariant();
            if (!MessageRoles.IsValid(senderRole))
                return CamelError(400, ErrorCodes.ValidationError, "senderRole phải là 'user' hoặc 'assistant'.");

            if (string.IsNullOrWhiteSpace(req.Content))
                return CamelError(400, ErrorCodes.ValidationError, "content không được để trống.");

            if (!string.IsNullOrWhiteSpace(req.Intent) && !ValidIntents.Contains(req.Intent.Trim()))
                return CamelError(400, ErrorCodes.ValidationError, "intent không hợp lệ (chấp nhận greeting, faq, rag, other).");

            if (!string.IsNullOrWhiteSpace(req.RouterTier) && !ValidRouterTiers.Contains(req.RouterTier.Trim()))
                return CamelError(400, ErrorCodes.ValidationError, "routerTier không hợp lệ (chấp nhận rule, semantic, llm).");

            if (!string.IsNullOrWhiteSpace(req.AnswerStatus) && !ValidAnswerStatuses.Contains(req.AnswerStatus.Trim()))
                return CamelError(400, ErrorCodes.ValidationError, "answerStatus không hợp lệ.");

            if (req.LatencyMs is < 0)
                return CamelError(400, ErrorCodes.ValidationError, "latencyMs không được âm.");

            // Validate citations input
            var citations = req.Citations ?? new List<MessageCitationInputDto>();
            var seenChunkIds = new HashSet<int>();
            for (var i = 0; i < citations.Count; i++)
            {
                var c = citations[i];
                if (c.ChunkId <= 0)
                    return CamelError(400, ErrorCodes.ValidationError, $"citations[{i}].chunkId phải lớn hơn 0.");
                if (!seenChunkIds.Add(c.ChunkId))
                    return CamelError(400, ErrorCodes.ValidationError, $"citations[{i}].chunkId bị trùng ({c.ChunkId}).");
                if (c.Rank <= 0)
                    return CamelError(400, ErrorCodes.ValidationError, $"citations[{i}].rank phải lớn hơn 0.");
            }

            // Validate faqSources input
            var faqSources = req.FaqSources ?? new List<MessageFaqSourceInputDto>();
            var seenFaqIds = new HashSet<int>();
            for (var i = 0; i < faqSources.Count; i++)
            {
                var f = faqSources[i];
                if (f.FaqId <= 0)
                    return CamelError(400, ErrorCodes.ValidationError, $"faqSources[{i}].faqId phải lớn hơn 0.");
                if (!seenFaqIds.Add(f.FaqId))
                    return CamelError(400, ErrorCodes.ValidationError, $"faqSources[{i}].faqId bị trùng ({f.FaqId}).");
            }

            // Kiểm tra phiên tồn tại và thuộc về người dùng trong JWT
            var userId = _currentUser.UserId;
            var session = await _db.ChatSessions
                .FirstOrDefaultAsync(s => s.Id == req.SessionId && s.UserId == userId && !s.IsDeleted, ct);

            if (session == null)
                return CamelError(404, ErrorCodes.NotFound, "Phiên trò chuyện không tồn tại hoặc không thuộc người dùng.");

            // Xác minh toàn bộ chunkId & faqId tồn tại trong DB trước khi ghi
            if (seenChunkIds.Count > 0)
            {
                var existingChunkIds = await _db.DocumentChunks
                    .Where(ch => seenChunkIds.Contains(ch.ChunkId))
                    .Select(ch => ch.ChunkId)
                    .ToListAsync(ct);

                var missingChunkId = seenChunkIds.FirstOrDefault(id => !existingChunkIds.Contains(id));
                if (missingChunkId > 0)
                    return CamelError(400, ErrorCodes.ValidationError, $"Không tìm thấy DocumentChunk có chunkId={missingChunkId}.");
            }

            if (seenFaqIds.Count > 0)
            {
                var existingFaqIds = await _db.Faqs
                    .Where(f => seenFaqIds.Contains(f.Id))
                    .Select(f => f.Id)
                    .ToListAsync(ct);

                var missingFaqId = seenFaqIds.FirstOrDefault(id => !existingFaqIds.Contains(id));
                if (missingFaqId > 0)
                    return CamelError(400, ErrorCodes.ValidationError, $"Không tìm thấy FAQ có faqId={missingFaqId}.");
            }

            var now = DateTime.UtcNow;

            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                var maxSeqNo = await _db.ChatMessages
                    .Where(m => m.SessionId == session.Id)
                    .MaxAsync(m => (int?)m.SeqNo, ct) ?? 0;

                var message = new ChatMessage
                {
                    SessionId = session.Id,
                    SeqNo = maxSeqNo + 1,
                    Role = senderRole!,
                    Content = req.Content.Trim(),
                    Intent = NormalizeIntent(req.Intent),
                    RouterTier = NormalizeRouterTier(req.RouterTier),
                    AnswerStatus = NormalizeAnswerStatus(req.AnswerStatus),
                    TraceId = string.IsNullOrWhiteSpace(req.TraceId) ? null : req.TraceId.Trim(),
                    LatencyMs = req.LatencyMs,
                    CreatedAt = now
                };

                _db.ChatMessages.Add(message);
                await _db.SaveChangesAsync(ct);

                if (citations.Count > 0)
                {
                    var citationEntities = citations
                        .OrderBy(c => c.Rank)
                        .Select(c => new MessageCitation
                        {
                            MessageId = message.Id,
                            ChunkId = c.ChunkId,
                            CitationLabel = string.IsNullOrWhiteSpace(c.Label) ? $"[{c.Rank}]" : c.Label.Trim(),
                            Rank = c.Rank,
                            Score = c.Score
                        });

                    _db.MessageCitations.AddRange(citationEntities);
                }

                if (faqSources.Count > 0)
                {
                    var faqEntities = faqSources.Select(f => new MessageFaqSource
                    {
                        MessageId = message.Id,
                        FaqId = f.FaqId,
                        MatchScore = f.Score
                    });

                    _db.MessageFaqSources.AddRange(faqEntities);
                }

                session.UpdatedAt = now;
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return StatusCode(201, ApiResponse<CreateInternalMessageResponse>.Ok(
                    new CreateInternalMessageResponse(message.Id)));
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        }

        private static string? NormalizeIntent(string? raw) =>
            string.IsNullOrWhiteSpace(raw) ? null : raw.Trim().ToLowerInvariant();

        private static string? NormalizeRouterTier(string? raw) =>
            string.IsNullOrWhiteSpace(raw) ? null : raw.Trim().ToLowerInvariant();

        private static string? NormalizeAnswerStatus(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return ValidAnswerStatuses.FirstOrDefault(v => v.Equals(raw.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private IActionResult CamelError(int status, string code, string message)
        {
            return new ContentResult
            {
                StatusCode = status,
                ContentType = "application/json; charset=utf-8",
                Content = JsonSerializer.Serialize(ApiResponse<object>.Fail(code, message), CamelJson)
            };
        }
    }
}