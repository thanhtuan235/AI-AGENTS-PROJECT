using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EOffice.Mock.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Formatters;
using System.Text.Json.Serialization.Metadata;

namespace EOffice.Mock.Common
{
    /// <summary>Kiểm tra header X-Service-Key cho API nội bộ (D1, D2).</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class ServiceKeyAuthAttribute : Attribute, IAsyncActionFilter
    {
        public const string HeaderName = "X-Service-Key";

        private static readonly JsonSerializerOptions CamelJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var cfg = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
            var expectedKey = cfg["ServiceAuth:Key"]
                              ?? cfg["SERVICE_KEY"]
                              ?? cfg["INTERNAL_SERVICE_KEY"];

            if (string.IsNullOrWhiteSpace(expectedKey))
            {
                await WriteCamelErrorAsync(context.HttpContext, 500, ErrorCodes.InternalError,
                    "SERVICE_KEY chưa được cấu hình trên máy chủ.");
                return;
            }

            if (!context.HttpContext.Request.Headers.TryGetValue(HeaderName, out var providedValues))
            {
                await WriteCamelErrorAsync(context.HttpContext, 401, ErrorCodes.Unauthorized,
                    "Thiếu header X-Service-Key.");
                return;
            }

            var providedKey = providedValues.ToString();
            if (!FixedTimeEquals(providedKey, expectedKey))
            {
                await WriteCamelErrorAsync(context.HttpContext, 401, ErrorCodes.Unauthorized,
                    "Khóa dịch vụ X-Service-Key không hợp lệ.");
                return;
            }

            await next();
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            var aBytes = Encoding.UTF8.GetBytes(a);
            var bBytes = Encoding.UTF8.GetBytes(b);
            return aBytes.Length == bBytes.Length && CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
        }

        private static async Task WriteCamelErrorAsync(HttpContext ctx, int status, string code, string message)
        {
            if (ctx.Response.HasStarted) return;
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            await ctx.Response.WriteAsJsonAsync(ApiResponse<object>.Fail(code, message), CamelJson);
        }
    }

    /// <summary>Serialize response của controller theo camelCase (không ảnh hưởng các API Phase 0 snake_case).</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class CamelCaseJsonAttribute : Attribute, IResultFilter
    {
        private static readonly SystemTextJsonOutputFormatter CamelFormatter = new(new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
        });

        public void OnResultExecuting(ResultExecutingContext context)
        {
            if (context.Result is ObjectResult objectResult)
            {
                objectResult.Formatters.Clear();
                objectResult.Formatters.Add(CamelFormatter);
            }
        }

        public void OnResultExecuted(ResultExecutedContext context) { }
    }
}