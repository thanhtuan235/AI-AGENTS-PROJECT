using System.Text.Json;
using EOffice.Mock.DTOs;

namespace EOffice.Mock.Common
{
    /// <summary>5 mã lỗi duy nhất được phép trả ra ngoài (hợp đồng Phase 0).</summary>
    public static class ErrorCodes
    {
        public const string ValidationError = "VALIDATION_ERROR";
        public const string NotFound = "NOT_FOUND";
        public const string PermissionDenied = "PERMISSION_DENIED";
        public const string Unauthorized = "UNAUTHORIZED";
        public const string InternalError = "INTERNAL_ERROR";

        public static string FromStatus(int status) => status switch
        {
            400 or 422 => ValidationError,
            401 => Unauthorized,
            403 => PermissionDenied,
            404 => NotFound,
            _ => InternalError
        };
    }

    public static class ErrorWriter
    {
        public static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        };

        public static async Task WriteAsync(HttpContext ctx, int status, string code, string message)
        {
            if (ctx.Response.HasStarted) return;
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            await ctx.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(code, message), JsonOptions);
        }
    }

    /// <summary>Exception không lường trước -> 500 INTERNAL_ERROR, không lộ stack trace.</summary>
    public class ExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<ExceptionMiddleware> _log;

        public ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> log)
        {
            _next = next;
            _log = log;
        }

        public async Task InvokeAsync(HttpContext ctx)
        {
            try
            {
                await _next(ctx);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Lỗi không xử lý: {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
                await ErrorWriter.WriteAsync(ctx, 500, ErrorCodes.InternalError, "Hệ thống gặp lỗi, vui lòng thử lại sau.");
            }
        }
    }
}
