using System.Text.Json;
using System.Text.RegularExpressions;
using eOfficeChatbot.Api.Auth;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.Data;
using eOfficeChatbot.Api.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace eOfficeChatbot.Api.Controllers
{
    /// <summary>C1, C2, C3 – Quản lý phiên chat và lịch sử tin nhắn kèm trích dẫn.</summary>
    [ApiController]
    [CamelCaseJson]
    [Route("api/chatbot/sessions")]
    public class ChatController : ControllerBase
    {
        private static readonly JsonSerializerOptions CamelJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly ChatbotDbContext _db;
        private readonly ICurrentUser _currentUser;

        public ChatController(ChatbotDbContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        // C1: GET /api/chatbot/sessions
        [HttpGet]
        public async Task<IActionResult> ListSessions(CancellationToken ct = default)
        {
            var userId = _currentUser.UserId;

            var sessions = await _db.ChatSessions
                .AsNoTracking()
                .Where(s => s.UserId == userId && !s.IsDeleted)
                .OrderByDescending(s => s.UpdatedAt)
                .Select(s => new ChatSessionDto(
                    s.Id,
                    s.Title,
                    DateTime.SpecifyKind(s.UpdatedAt, DateTimeKind.Utc)))
                .ToListAsync(ct);

            return Ok(ApiResponse<List<ChatSessionDto>>.Ok(sessions));
        }

        // C2: GET /api/chatbot/sessions/{sessionId}/messages
        [HttpGet("{sessionId:int}/messages")]
        public async Task<IActionResult> GetSessionMessages(int sessionId, CancellationToken ct = default)
        {
            var userId = _currentUser.UserId;

            var sessionExists = await _db.ChatSessions
                .AsNoTracking()
                .AnyAsync(s => s.Id == sessionId && s.UserId == userId && !s.IsDeleted, ct);

            if (!sessionExists)
                return CamelNotFound("Phiên trò chuyện không tồn tại hoặc không thuộc người dùng.");

            var messages = await _db.ChatMessages
                .AsNoTracking()
                .Where(m => m.SessionId == sessionId)
                .Include(m => m.Citations)
                    .ThenInclude(mc => mc.Chunk)
                        .ThenInclude(ch => ch!.KnowledgeDocument)
                .OrderBy(m => m.SeqNo)
                .ThenBy(m => m.CreatedAt)
                .ThenBy(m => m.Id)
                .ToListAsync(ct);

            var items = messages.Select(m =>
            {
                var citations = m.Citations
                    .OrderBy(mc => mc.Rank)
                    .ThenBy(mc => mc.ChunkId)
                    .Select(mc =>
                    {
                        var chunk = mc.Chunk;
                        var doc = chunk?.KnowledgeDocument;
                        var docId = doc?.SourceDocumentId ?? 0;
                        var url = !string.IsNullOrWhiteSpace(doc?.SourceUrl)
                            ? doc!.SourceUrl!
                            : (docId > 0 ? $"/api/eoffice/documents/{docId}/file" : string.Empty);

                        return new CitationDto(
                            Label: mc.CitationLabel,
                            DocumentId: docId,
                            Title: doc?.Title ?? string.Empty,
                            Version: doc?.Version ?? chunk?.DocVersion ?? string.Empty,
                            ChunkIndex: chunk?.ChunkIndex ?? 0,
                            Snippet: BuildSnippet(chunk?.Content),
                            Url: url
                        );
                    })
                    .ToList();

                return new ChatMessageHistoryDto(
                    MessageId: m.Id,
                    SenderRole: m.Role,
                    Content: m.Content,
                    Intent: m.Intent,
                    AnswerStatus: m.AnswerStatus,
                    Citations: citations,
                    CreatedAt: DateTime.SpecifyKind(m.CreatedAt, DateTimeKind.Utc)
                );
            }).ToList();

            return Ok(ApiResponse<List<ChatMessageHistoryDto>>.Ok(items));
        }

        // C3: DELETE /api/chatbot/sessions/{sessionId}
        [HttpDelete("{sessionId:int}")]
        public async Task<IActionResult> DeleteSession(int sessionId, CancellationToken ct = default)
        {
            var userId = _currentUser.UserId;

            var session = await _db.ChatSessions
                .FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId && !s.IsDeleted, ct);

            if (session == null)
                return CamelNotFound("Phiên trò chuyện không tồn tại hoặc không thuộc người dùng.");

            session.IsDeleted = true;
            session.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            return NoContent();
        }

        private static string BuildSnippet(string? content, int maxLength = 240)
        {
            if (string.IsNullOrWhiteSpace(content)) return string.Empty;

            var normalized = Regex.Replace(content.Trim(), @"\s+", " ");
            if (normalized.Length <= maxLength) return normalized;

            var cut = normalized[..maxLength];
            var lastSpace = cut.LastIndexOf(' ');
            if (lastSpace > maxLength / 2)
                cut = cut[..lastSpace];

            return cut.TrimEnd(',', ';', ':', '.') + "...";
        }

        private IActionResult CamelNotFound(string message)
        {
            return new ContentResult
            {
                StatusCode = 404,
                ContentType = "application/json; charset=utf-8",
                Content = JsonSerializer.Serialize(ApiResponse<object>.Fail(ErrorCodes.NotFound, message), CamelJson)
            };
        }
    }
}