namespace eOfficeChatbot.Api.Common
{
    /// <summary>Định dạng phản hồi chung theo hợp đồng Phase 0:
    /// { "success": true, "data": {...}, "error": null }
    /// { "success": false, "data": null, "error": { "code": "...", "message": "..." } }</summary>
    public record ApiError(string Code, string Message);

    public record ApiResponse<T>(bool Success, T? Data, ApiError? Error)
    {
        public static ApiResponse<T> Ok(T data) => new(true, data, null);
        public static ApiResponse<T> Fail(string code, string message) => new(false, default, new ApiError(code, message));
    }

    /// <summary>5 mã lỗi duy nhất được phép trả ra ngoài.</summary>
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

    /// <summary>Ném trong controller để trả lỗi theo định dạng chung; ExceptionMiddleware bắt và ghi ra.</summary>
    public class ApiException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }

        public ApiException(int statusCode, string code, string message) : base(message)
        {
            StatusCode = statusCode;
            Code = code;
        }

        public static ApiException NotFound(string message) => new(404, ErrorCodes.NotFound, message);
        public static ApiException Validation(string message) => new(400, ErrorCodes.ValidationError, message);
        public static ApiException Unauthorized(string message = "Phiên đăng nhập không hợp lệ.") =>
            new(401, ErrorCodes.Unauthorized, message);
    }
}
