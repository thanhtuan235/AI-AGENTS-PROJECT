using System.Text.Json;
using EOffice.Mock.Data;
using EOffice.Mock.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EOffice.Mock.Controllers
{
    /// <summary>B5 – API đọc cho tool của chatbot, đúng hợp đồng Phase 0 (JSON snake_case).
    /// Chatbot Backend gọi qua EOfficeClient và forward nguyên token người dùng.
    /// Tự kiểm quyền theo token; không có quyền thì trả 404 như không tồn tại.</summary>
    [ApiController]
    [Authorize]
    [Route("eoffice")]
    public class EOfficeController : ControllerBase
    {
        private const string RequestNotFoundMsg = "Không tìm thấy yêu cầu phù hợp.";

        private readonly EOfficeMockDbContext _db;

        public EOfficeController(EOfficeMockDbContext db) => _db = db;

        // GET /eoffice/requests?status=&type=&limit=  -> đơn của user trong token
        [HttpGet("requests")]
        public async Task<IActionResult> ListMyRequests(
            [FromQuery] string? status, [FromQuery] string? type, [FromQuery] int limit = 20)
        {
            var (userId, _, _) = Claims();

            var query = _db.Requests.AsNoTracking()
                .Include(r => r.RequestType)
                .Where(r => r.UserID == userId);

            if (!string.IsNullOrWhiteSpace(status) && status != "all")
                query = query.Where(r => r.CurrentStatus == status);
            if (!string.IsNullOrWhiteSpace(type) && type != "all")
                query = query.Where(r => r.RequestType!.TypeCode == type);

            var rows = await query
                .OrderByDescending(r => r.CreatedAt)
                .Take(Math.Clamp(limit, 1, 50))
                .Select(r => new RequestSummaryDto(
                    r.RequestID, r.RequestType!.TypeCode, r.Title, r.CurrentStatus, r.CreatedAt))
                .ToListAsync();

            return Ok(ApiResponse<List<RequestSummaryDto>>.Ok(rows.Select(r => r with { CreatedAt = Utc(r.CreatedAt) }).ToList()));
        }

        // GET /eoffice/requests/{id}  -> chủ đơn, Manager cùng phòng ban, hoặc Admin
        [HttpGet("requests/{id:int}")]
        public async Task<IActionResult> GetRequest(int id)
        {
            var (userId, role, deptId) = Claims();

            var r = await _db.Requests.AsNoTracking()
                .Include(x => x.User)
                .Include(x => x.RequestType)
                .Include(x => x.Approvals).ThenInclude(a => a.WorkflowStep).ThenInclude(ws => ws!.ApproverRole)
                .Include(x => x.Approvals).ThenInclude(a => a.ActedByUser)
                .FirstOrDefaultAsync(x => x.RequestID == id);

            var allowed = r != null && (
                r.UserID == userId
                || (role == "Manager" && r.User?.DepartmentID == deptId)
                || role == "Admin");
            if (!allowed)
                return NotFound(ApiResponse<object>.Fail("NOT_FOUND", RequestNotFoundMsg));

            var approvals = r!.Approvals
                .OrderBy(a => a.StepOrder)
                .Select(a => new ApprovalDto(
                    a.StepOrder,
                    a.WorkflowStep?.StepName,
                    a.WorkflowStep?.ApproverRole?.RoleName,
                    a.Status,
                    a.ActedByUser?.FullName,
                    a.ActedAt.HasValue ? Utc(a.ActedAt.Value) : null,
                    a.Comment))
                .ToList();

            var dto = new RequestDetailDto(
                r.RequestID,
                r.RequestType?.TypeCode,
                r.RequestType?.TypeName,
                r.Title,
                r.CurrentStatus,
                Utc(r.CreatedAt),
                Utc(r.UpdatedAt),
                r.User?.FullName,
                ParseJson(r.Payload, "{}"),
                approvals.FirstOrDefault(a => a.Status == "Pending"),
                approvals);

            return Ok(ApiResponse<RequestDetailDto>.Ok(dto));
        }

        // GET /eoffice/forms/{type}  -> biểu mẫu đang hiệu lực mới nhất của loại đơn (Leave | Purchase | RoomBooking)
        [HttpGet("forms/{type}")]
        public async Task<IActionResult> GetForm(string type)
        {
            var form = await _db.FormTemplates.AsNoTracking()
                .Include(f => f.RequestType)
                .Where(f => f.IsActive && f.RequestType!.IsActive && f.RequestType.TypeCode == type)
                .OrderByDescending(f => f.TemplateID)
                .FirstOrDefaultAsync();

            if (form == null)
                return NotFound(ApiResponse<object>.Fail("NOT_FOUND", "Không tìm thấy biểu mẫu phù hợp."));

            var dto = new FormDto(
                form.TemplateID,
                form.Title,
                form.RequestType!.TypeCode,
                form.Version,
                AbsoluteUrl(form.DownloadUrl),
                ParseJson(form.FieldsJson, "[]"),
                form.Instructions);

            return Ok(ApiResponse<FormDto>.Ok(dto));
        }

        // ---------- helper ----------

        private (int UserId, string Role, int DeptId) Claims()
        {
            int.TryParse(User.FindFirst("sub")?.Value, out var userId);
            int.TryParse(User.FindFirst("dept_id")?.Value, out var deptId);
            return (userId, User.FindFirst("role")?.Value ?? "Employee", deptId);
        }

        /// <summary>DownloadUrl trong seed là đường dẫn tương đối (/forms/...) -> đổi thành URL đầy đủ của Mock.
        /// File thật đặt ở wwwroot/forms/.</summary>
        private string? AbsoluteUrl(string? url) =>
            string.IsNullOrWhiteSpace(url) || url.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                ? url
                : $"{Request.Scheme}://{Request.Host}{(url.StartsWith('/') ? url : "/" + url)}";

        private static DateTime Utc(DateTime d) => DateTime.SpecifyKind(d, DateTimeKind.Utc);

        private static JsonElement ParseJson(string? json, string fallback)
        {
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? fallback : json);
                return doc.RootElement.Clone();
            }
            catch (JsonException)
            {
                using var doc = JsonDocument.Parse(fallback);
                return doc.RootElement.Clone();
            }
        }
    }

    // DTO ra (snake_case nhờ JsonNamingPolicy.SnakeCaseLower trong Program.cs)
    public record RequestSummaryDto(int Id, string RequestType, string Title, string Status, DateTime CreatedAt);

    public record ApprovalDto(int StepOrder, string? StepName, string? ApproverRole, string Status,
                              string? ActedBy, DateTime? ActedAt, string? Comment);

    public record RequestDetailDto(int Id, string? RequestType, string? RequestTypeName, string Title, string Status,
                                   DateTime CreatedAt, DateTime UpdatedAt, string? RequesterName, JsonElement Payload,
                                   ApprovalDto? CurrentStep, List<ApprovalDto> Approvals);

    public record FormDto(int Id, string Title, string Category, string Version, string? DownloadUrl,
                          JsonElement Fields, string? Instructions);
}
