using System.Text.Json;
using eOfficeChatbot.Api.Auth;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.Data;
using eOfficeChatbot.Api.DTOs;
using eOfficeChatbot.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace eOfficeChatbot.Api.Controllers
{
    /// <summary>B4 – API phiên chat. Mọi truy vấn đều lọc theo user trong token;
    /// phiên của người khác trả 404 như không tồn tại.</summary>
    [ApiController]
    [Authorize]
    [Route("api/chat")]
    public class ChatController : ControllerBase
    {
        public const string SessionNotFoundMsg = "Không tìm thấy phiên trò chuyện.";
        private const string DefaultTitle = "Cuộc trò chuyện mới";

        private readonly ChatbotDbContext _db;
        private readonly ICurrentUser _user;

        public ChatController(ChatbotDbContext db, ICurrentUser user)
        {
            _db = db;
            _user = user;
        }

        // POST /api/chat/sessions  {title?}  -> {session_id, title, created_at, updated_at}
        [HttpPost("sessions")]
        public async Task<ActionResult<ApiResponse<SessionDto>>> CreateSession([FromBody] CreateSessionRequest? req)
        {
            var title = req?.Title?.Trim();
            var session = new ChatSession
            {
                UserId = _user.UserId,
                Title = string.IsNullOrEmpty(title) ? DefaultTitle : Truncate(title, 200)
            };
            _db.ChatSessions.Add(session);
            await _db.SaveChangesAsync();

            return Ok(ApiResponse<SessionDto>.Ok(ToDto(session)));
        }

        // GET /api/chat/sessions  -> [{session_id, title, created_at, updated_at}] của user trong token
        [HttpGet("sessions")]
        public async Task<ActionResult<ApiResponse<List<SessionDto>>>> GetSessions([FromQuery] int limit = 50)
        {
            var userId = _user.UserId;
            var sessions = await _db.ChatSessions
                .AsNoTracking()
                .Where(s => s.UserId == userId)
                .OrderByDescending(s => s.UpdatedAt)
                .Take(Math.Clamp(limit, 1, 200))
                .ToListAsync();

            return Ok(ApiResponse<List<SessionDto>>.Ok(sessions.Select(ToDto).ToList()));
        }

        // GET /api/chat/sessions/{id}/messages  -> chỉ chủ phiên
        [HttpGet("sessions/{sessionId:int}/messages")]
        public async Task<ActionResult<ApiResponse<List<MessageDto>>>> GetMessages(int sessionId)
        {
            await GetOwnedSessionAsync(sessionId, tracking: false);

            var rows = await _db.ChatMessages
                .AsNoTracking()
                .Where(m => m.SessionId == sessionId)
                .OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
                .ToListAsync();

            return Ok(ApiResponse<List<MessageDto>>.Ok(rows.Select(ToDto).ToList()));
        }

        // POST /api/chat/messages  {session_id, role, content, intent?, router_tier?, sources?, trace_id?} -> {message_id}
        // AI Service gọi 2 lần mỗi lượt: lưu tin user (trước graph) và tin assistant (sau graph).
        [HttpPost("messages")]
        public async Task<ActionResult<ApiResponse<MessageCreatedDto>>> SaveMessage([FromBody] SaveMessageRequest req)
        {
            if (!MessageRoles.IsValid(req.Role))
                throw ApiException.Validation("role phải là 'user' hoặc 'assistant'.");
            if (string.IsNullOrWhiteSpace(req.Content))
                throw ApiException.Validation("Nội dung tin nhắn không được để trống.");

            var sourcesJson = "[]";
            if (req.Sources is { } src && src.ValueKind != JsonValueKind.Null && src.ValueKind != JsonValueKind.Undefined)
            {
                if (src.ValueKind != JsonValueKind.Array)
                    throw ApiException.Validation("sources phải là một mảng.");
                sourcesJson = src.GetRawText();
            }

            var session = await GetOwnedSessionAsync(req.SessionId!.Value, tracking: true);

            var now = DateTime.UtcNow;
            var msg = new ChatMessage
            {
                SessionId = session.Id,
                Role = req.Role,
                Content = req.Content,
                Intent = req.Intent,
                RouterTier = req.RouterTier,
                SourcesJson = sourcesJson,
                TraceId = req.TraceId,
                CreatedAt = now
            };
            _db.ChatMessages.Add(msg);

            session.UpdatedAt = now;
            // Phiên tạo không kèm title -> lấy câu hỏi đầu tiên làm tiêu đề
            if (req.Role == MessageRoles.User && session.Title == DefaultTitle)
                session.Title = Truncate(req.Content.Trim(), 50);

            await _db.SaveChangesAsync();
            return Ok(ApiResponse<MessageCreatedDto>.Ok(new MessageCreatedDto(msg.Id)));
        }

        // ---------- helper ----------

        private async Task<ChatSession> GetOwnedSessionAsync(int sessionId, bool tracking)
        {
            var userId = _user.UserId;
            var query = tracking ? _db.ChatSessions : _db.ChatSessions.AsNoTracking();
            return await query.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId)
                   ?? throw ApiException.NotFound(SessionNotFoundMsg);
        }

        private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

        private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

        private static SessionDto ToDto(ChatSession s) =>
            new(s.Id, s.Title, Utc(s.CreatedAt), Utc(s.UpdatedAt));

        private static MessageDto ToDto(ChatMessage m) =>
            new(m.Id, m.Role, m.Content, m.Intent, m.RouterTier, ParseSources(m.SourcesJson), m.TraceId, Utc(m.CreatedAt));

        private static JsonElement ParseSources(string? json)
        {
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json);
                return doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                using var empty = JsonDocument.Parse("[]");
                return empty.RootElement.Clone();
            }
        }
    }
}
