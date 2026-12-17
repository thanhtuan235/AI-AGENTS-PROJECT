using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using eOfficeChatbot.Api.Auth;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.Data;
using eOfficeChatbot.Api.DTOs;
using eOfficeChatbot.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eOfficeChatbot.Api.Controllers
{
    /// <summary>
    /// API nội bộ hội thoại cho AI Service (contract v1.2.1 §4.2): I1 tạo phiên, I2 so khớp FAQ,
    /// I3 tìm kiếm tài liệu. Yêu cầu cả X-Service-Key và JWT người dùng (userId/role lấy từ token).
    /// </summary>
    [ApiController]
    [ServiceKeyAuth]
    [CamelCaseJson]
    [Route("internal")]
    public class InternalChatToolsController : ControllerBase
    {
        private const int MaxTopK = 20;
        private const int RrfK = 60;
        private static readonly string[] PrivilegedRoles = { "Manager", "Admin" };

        private readonly ChatbotDbContext _db;
        private readonly ICurrentUser _currentUser;

        public InternalChatToolsController(ChatbotDbContext db, ICurrentUser currentUser)
        {
            _db = db;
            _currentUser = currentUser;
        }

        // ------------------------------------------------------------------ I1
        /// <summary>I1: tạo phiên mới cho người dùng trong JWT. 201 {sessionId, threadId}.</summary>
        [HttpPost("sessions")]
        public async Task<IActionResult> CreateSession([FromBody] CreateInternalSessionRequest? req, CancellationToken ct)
        {
            var title = string.IsNullOrWhiteSpace(req?.Title) ? "Cuộc trò chuyện mới" : req!.Title!.Trim();
            if (title.Length > 200) title = title[..200];

            var now = DateTime.UtcNow;
            var session = new ChatSession
            {
                UserId = _currentUser.UserId,
                Title = title,
                ThreadId = Guid.NewGuid().ToString("N"),
                CreatedAt = now,
                UpdatedAt = now
            };
            _db.ChatSessions.Add(session);
            await _db.SaveChangesAsync(ct);

            return StatusCode(201, ApiResponse<CreateInternalSessionResponse>.Ok(
                new CreateInternalSessionResponse(session.Id, session.ThreadId!)));
        }

        // ------------------------------------------------------------------ I2
        /// <summary>I2: so khớp FAQ đã duyệt theo cosine, lấy điểm cao nhất giữa câu chuẩn và các biến thể.
        /// FAQ Restricted/Department chỉ Manager/Admin thấy.</summary>
        [HttpPost("faq/match")]
        public async Task<IActionResult> MatchFaq([FromBody] FaqMatchRequest req, CancellationToken ct)
        {
            if (!VectorHelper.IsValidVector(req.Embedding, out var vecErr))
                throw ApiException.Validation(vecErr!);
            var topK = Math.Clamp(req.TopK ?? 3, 1, MaxTopK);
            var privileged = PrivilegedRoles.Contains(_currentUser.Role, StringComparer.OrdinalIgnoreCase);

            const string sql = @"
DECLARE @q VECTOR(1024) = CAST(@qjson AS VECTOR(1024));
WITH Visible AS (
    SELECT f.Id FROM Faqs f
    WHERE f.Status IN ('Approved', 'Active')
      AND (f.AccessLevel IN ('Public', 'Internal') OR @privileged = 1)
),
Scores AS (
    SELECT f.Id AS FaqId, 1.0 - VECTOR_DISTANCE('cosine', f.Embedding, @q) AS Score
    FROM Faqs f JOIN Visible v ON v.Id = f.Id
    WHERE f.Embedding IS NOT NULL
    UNION ALL
    SELECT fv.FaqId, 1.0 - VECTOR_DISTANCE('cosine', fv.Embedding, @q)
    FROM FaqVariants fv JOIN Visible v ON v.Id = fv.FaqId
    WHERE fv.Embedding IS NOT NULL
),
Best AS (
    SELECT TOP (@topK) FaqId, MAX(Score) AS Score
    FROM Scores GROUP BY FaqId ORDER BY MAX(Score) DESC
)
SELECT b.FaqId, f.Question, f.Answer, b.Score
FROM Best b JOIN Faqs f ON f.Id = b.FaqId
ORDER BY b.Score DESC;";

            var items = new List<FaqMatchItem>();
            await using var cmd = await CreateCommandAsync(sql, ct,
                ("@qjson", VectorHelper.ToSqlVectorJson(req.Embedding)),
                ("@privileged", privileged ? 1 : 0),
                ("@topK", topK));
            await using (var rd = await cmd.ExecuteReaderAsync(ct))
            {
                while (await rd.ReadAsync(ct))
                    items.Add(new FaqMatchItem(rd.GetInt32(0), rd.GetString(1), rd.GetString(2),
                        Math.Round(Convert.ToDouble(rd.GetValue(3), CultureInfo.InvariantCulture), 4)));
            }
            return Ok(ApiResponse<List<FaqMatchItem>>.Ok(items));
        }

        // ------------------------------------------------------------------ I3
        /// <summary>
        /// I3: tìm kiếm hybrid trên DocumentChunk đang hiệu lực, đã lọc quyền theo JWT ngay trong SQL.
        /// Xếp hạng bằng RRF (k = 60) của hai danh sách: vector (cosine) và từ khóa (không dấu).
        /// score trả về = độ tương đồng cosine để AI Service kiểm ngưỡng căn cứ.
        /// </summary>
        [HttpPost("tools/search-documents")]
        public async Task<IActionResult> SearchDocuments([FromBody] SearchDocumentsRequest req, CancellationToken ct)
        {
            if (!VectorHelper.IsValidVector(req.Embedding, out var vecErr))
                throw ApiException.Validation(vecErr!);
            var topK = Math.Clamp(req.TopK ?? 8, 1, MaxTopK);

            const string sql = @"
DECLARE @q VECTOR(1024) = CAST(@qjson AS VECTOR(1024));
SELECT c.ChunkId, k.SourceDocumentId, k.Title, k.Version, c.ChunkIndex, c.Content, k.SourceUrl,
       1.0 - VECTOR_DISTANCE('cosine', c.Embedding, @q) AS Score
FROM DocumentChunks c
JOIN KnowledgeDocuments k ON k.KnowledgeDocId = c.KnowledgeDocId
WHERE c.IsActive = 1 AND c.Embedding IS NOT NULL
  AND k.IndexStatus = 'Indexed'
  AND (k.EffectiveDate IS NULL OR k.EffectiveDate <= SYSUTCDATETIME())
  AND (k.ExpiryDate IS NULL OR k.ExpiryDate > SYSUTCDATETIME())
  AND (
        c.AccessLevel IN ('Public', 'Internal')
     OR (c.AccessLevel = 'Restricted' AND ';' + ISNULL(c.RoleScope, '') + ';' LIKE '%;' + @role + ';%')
     OR (c.AccessLevel = 'Department' AND ';' + ISNULL(c.DepartmentScope, '') + ';' LIKE '%;' + @dept + ';%')
  )
  AND (@category IS NULL OR k.Category = @category)
  AND (@fromDate IS NULL OR k.EffectiveDate >= @fromDate);";

            var rows = new List<SearchDocumentItem>();
            await using var cmd = await CreateCommandAsync(sql, ct,
                ("@qjson", VectorHelper.ToSqlVectorJson(req.Embedding)),
                ("@role", _currentUser.Role),
                ("@dept", _currentUser.DeptId?.ToString(CultureInfo.InvariantCulture) ?? "-"),
                ("@category", (object?)req.Filters?.Category ?? DBNull.Value),
                ("@fromDate", (object?)req.Filters?.FromDate ?? DBNull.Value));
            await using (var rd = await cmd.ExecuteReaderAsync(ct))
            {
                while (await rd.ReadAsync(ct))
                    rows.Add(new SearchDocumentItem(
                        rd.GetInt32(0), rd.GetInt32(1), rd.GetString(2), rd.GetString(3), rd.GetInt32(4),
                        rd.GetString(5), Math.Round(Convert.ToDouble(rd.GetValue(7), CultureInfo.InvariantCulture), 4),
                        rd.IsDBNull(6) ? null : rd.GetString(6)));
            }
            if (rows.Count == 0)
                return Ok(ApiResponse<List<SearchDocumentItem>>.Ok(rows));

            // Hybrid: RRF giữa xếp hạng vector và xếp hạng từ khóa
            var queryTokens = Tokens(req.Query).ToHashSet();
            var byVector = rows.OrderByDescending(r => r.Score).ToList();
            var byKeyword = rows
                .Select(r => (Row: r, Hits: Tokens(r.Title + " " + r.Content).ToHashSet().Count(queryTokens.Contains)))
                .OrderByDescending(x => x.Hits).Select(x => x.Row).ToList();

            var rrf = new Dictionary<int, double>();
            foreach (var ranking in new[] { byVector, byKeyword })
                for (var i = 0; i < ranking.Count; i++)
                    rrf[ranking[i].ChunkId] = rrf.GetValueOrDefault(ranking[i].ChunkId) + 1.0 / (RrfK + i + 1);

            var result = rows.OrderByDescending(r => rrf[r.ChunkId]).Take(topK).ToList();
            return Ok(ApiResponse<List<SearchDocumentItem>>.Ok(result));
        }

        // ------------------------------------------------------------------ helpers
        private async Task<DbCommand> CreateCommandAsync(string sql, CancellationToken ct,
            params (string Name, object Value)[] parameters)
        {
            var conn = _db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
                await conn.OpenAsync(ct);
            var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (name, value) in parameters)
            {
                var p = new SqlParameter(name, value ?? DBNull.Value);
                if (name == "@qjson") { p.SqlDbType = SqlDbType.NVarChar; p.Size = -1; }
                cmd.Parameters.Add(p);
            }
            return cmd;
        }

        /// <summary>Tách từ: chữ thường, bỏ dấu tiếng Việt (đ -> d) – thay cho full-text index ở Phase 2.</summary>
        private static IEnumerable<string> Tokens(string text)
        {
            var normalized = (text ?? string.Empty).ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (var ch in normalized)
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                    sb.Append(ch == 'đ' ? 'd' : ch);
            return Regex.Matches(sb.ToString(), "[a-z0-9]+").Select(m => m.Value);
        }
    }
}
