using System.Text.Json;
using System.Text.RegularExpressions;
using eOfficeChatbot.Api.Auth;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.EOffice;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace eOfficeChatbot.Api.Controllers
{
    /// <summary>B5 – API đọc cho tool của AI Service, bọc eOffice qua EOfficeClient.
    /// Dữ liệu trong "data" giữ đúng hợp đồng: requests [{id, request_type, title, status, created_at}],
    /// request {id, request_type, title, status, created_at, requester_name, payload, ...},
    /// form {id, title, category, download_url, fields, ...}.</summary>
    [ApiController]
    [Authorize]
    [Route("api")]
    public class EOfficeProxyController : ControllerBase
    {
        private static readonly Regex SafeCode = new("^[A-Za-z]{1,50}$", RegexOptions.Compiled);

        private readonly EOfficeClient _eoffice;
        private readonly ICurrentUser _user;

        public EOfficeProxyController(EOfficeClient eoffice, ICurrentUser user)
        {
            _eoffice = eoffice;
            _user = user;
        }

        // GET /api/requests?status=&type=&limit=  -> đơn của user trong token
        [HttpGet("requests")]
        public async Task<ActionResult<ApiResponse<JsonElement>>> ListMyRequests(
            [FromQuery] string? status, [FromQuery] string? type, [FromQuery] int limit = 20, CancellationToken ct = default)
        {
            CheckCode(status, "status");
            CheckCode(type, "type");
            var data = await _eoffice.ListMyRequestsAsync(_user.Token, status, type, Math.Clamp(limit, 1, 50), ct);
            return Ok(ApiResponse<JsonElement>.Ok(data));
        }

        // GET /api/requests/{id}  -> chủ đơn hoặc Manager cùng phòng; không có quyền = 404
        [HttpGet("requests/{id:int}")]
        public async Task<ActionResult<ApiResponse<JsonElement>>> GetRequest(int id, CancellationToken ct = default)
        {
            if (id <= 0) throw ApiException.NotFound(EOfficeClient.RequestNotFoundMsg);
            var data = await _eoffice.GetRequestAsync(_user.Token, id, ct);
            return Ok(ApiResponse<JsonElement>.Ok(data));
        }

        // GET /api/forms/{type}  (Leave | Purchase | RoomBooking)
        [HttpGet("forms/{type}")]
        public async Task<ActionResult<ApiResponse<JsonElement>>> GetForm(string type, CancellationToken ct = default)
        {
            if (!SafeCode.IsMatch(type)) throw ApiException.Validation("Loại biểu mẫu không hợp lệ.");
            var data = await _eoffice.GetFormAsync(_user.Token, type, ct);
            return Ok(ApiResponse<JsonElement>.Ok(data));
        }

        private static void CheckCode(string? value, string name)
        {
            if (!string.IsNullOrEmpty(value) && !SafeCode.IsMatch(value))
                throw ApiException.Validation($"Giá trị {name} không hợp lệ.");
        }
    }
}
