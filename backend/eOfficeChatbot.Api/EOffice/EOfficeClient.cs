using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using eOfficeChatbot.Api.Common;

namespace eOfficeChatbot.Api.EOffice
{
    /// <summary>Adapter gọi eOffice (Mock ở Phase 0). Forward nguyên token người dùng;
    /// eOffice tự kiểm quyền. Mọi lỗi được chuẩn hóa về 5 mã chung trước khi trả cho AI Service.</summary>
    public class EOfficeClient
    {
        public const string RequestNotFoundMsg = "Không tìm thấy yêu cầu phù hợp.";

        private readonly HttpClient _http;
        private readonly ILogger<EOfficeClient> _log;

        public EOfficeClient(HttpClient http, ILogger<EOfficeClient> log)
        {
            _http = http;
            _log = log;
        }

        public Task<JsonElement> ListMyRequestsAsync(string token, string? status, string? type, int limit, CancellationToken ct)
        {
            var query = new Dictionary<string, string?> { ["limit"] = limit.ToString() };
            if (!string.IsNullOrWhiteSpace(status) && status != "all") query["status"] = status;
            if (!string.IsNullOrWhiteSpace(type) && type != "all") query["type"] = type;
            var path = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString("/eoffice/requests", query);
            return GetAsync(path, token, RequestNotFoundMsg, ct);
        }

        public Task<JsonElement> GetRequestAsync(string token, int id, CancellationToken ct) =>
            GetAsync($"/eoffice/requests/{id}", token, RequestNotFoundMsg, ct);

        public Task<JsonElement> GetFormAsync(string token, string type, CancellationToken ct) =>
            GetAsync($"/eoffice/forms/{Uri.EscapeDataString(type)}", token, "Không tìm thấy biểu mẫu phù hợp.", ct);

        // ---------- lõi ----------

        private async Task<JsonElement> GetAsync(string path, string token, string notFoundMsg, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            HttpResponseMessage res;
            try
            {
                res = await _http.SendAsync(req, ct);
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                _log.LogWarning("eOffice timeout: GET {Path}", path);
                throw Upstream("Hệ thống eOffice đang bận, vui lòng thử lại.");
            }
            catch (HttpRequestException ex)
            {
                _log.LogError(ex, "Không kết nối được eOffice: GET {Path}", path);
                throw Upstream("Không kết nối được hệ thống eOffice.");
            }

            using (res)
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                switch (res.StatusCode)
                {
                    case HttpStatusCode.OK:
                        return ExtractData(body, path);
                    case HttpStatusCode.Unauthorized:
                        throw ApiException.Unauthorized("Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại.");
                    case HttpStatusCode.Forbidden:
                    case HttpStatusCode.NotFound:
                        throw ApiException.NotFound(notFoundMsg);          // không lộ việc đơn có tồn tại
                    case HttpStatusCode.BadRequest:
                        throw ApiException.Validation(ErrorMessage(body) ?? "Dữ liệu không hợp lệ.");
                    default:
                        _log.LogError("eOffice GET {Path} -> {Status}: {Body}", path, (int)res.StatusCode,
                            body.Length > 500 ? body[..500] : body);
                        throw Upstream(ExceptionMiddleware.GenericErrorMessage);
                }
            }
        }

        private JsonElement ExtractData(string body, string path)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("success", out var ok))
                {
                    if (ok.ValueKind == JsonValueKind.True)
                        return root.TryGetProperty("data", out var data) ? data.Clone() : JsonDocument.Parse("null").RootElement.Clone();
                    throw ApiException.Validation(ErrorMessage(body) ?? "Có lỗi xảy ra.");
                }
                return root.Clone();   // không có envelope -> trả nguyên
            }
            catch (JsonException ex)
            {
                _log.LogError(ex, "eOffice trả JSON không hợp lệ: GET {Path}", path);
                throw Upstream(ExceptionMiddleware.GenericErrorMessage);
            }
        }

        private static string? ErrorMessage(string body)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                return doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object
                       && err.TryGetProperty("message", out var msg)
                    ? msg.GetString()
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static ApiException Upstream(string message) => new(502, ErrorCodes.InternalError, message);
    }
}
