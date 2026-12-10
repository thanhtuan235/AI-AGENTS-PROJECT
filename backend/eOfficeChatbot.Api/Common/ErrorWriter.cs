using System.Text.Json;

namespace eOfficeChatbot.Api.Common
{
    /// <summary>Ghi lỗi theo định dạng chung ra HttpResponse (dùng ở middleware, JwtBearer events, status code pages).</summary>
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

    /// <summary>Bắt mọi exception: ApiException -> đúng mã; còn lại -> 500 INTERNAL_ERROR, không lộ stack trace.</summary>
    public class ExceptionMiddleware
    {
        public const string GenericErrorMessage = "Hệ thống gặp lỗi, vui lòng thử lại sau.";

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
            catch (ApiException ex)
            {
                await ErrorWriter.WriteAsync(ctx, ex.StatusCode, ex.Code, ex.Message);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Lỗi không xử lý: {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
                await ErrorWriter.WriteAsync(ctx, 500, ErrorCodes.InternalError, GenericErrorMessage);
            }
        }
    }
}
