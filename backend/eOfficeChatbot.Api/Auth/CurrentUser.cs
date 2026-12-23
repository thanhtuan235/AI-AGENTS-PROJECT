using eOfficeChatbot.Api.Common;

namespace eOfficeChatbot.Api.Auth
{
    /// <summary>Người dùng của request hiện tại, đọc từ JWT đã được JwtBearer kiểm chữ ký.
    /// Không service nào nhận user_id từ body.</summary>
    public interface ICurrentUser
    {
        int UserId { get; }
        string Role { get; }
        int? DeptId { get; }
        string? Name { get; }
        /// <summary>Token gốc (không có chữ "Bearer"), để forward sang eOffice Mock ở B5.</summary>
        string Token { get; }
    }

    public class CurrentUser : ICurrentUser
    {
        private readonly IHttpContextAccessor _accessor;

        public CurrentUser(IHttpContextAccessor accessor) => _accessor = accessor;

        private HttpContext Ctx => _accessor.HttpContext
            ?? throw new InvalidOperationException("Không có HttpContext.");

        private string? Claim(string type) => Ctx.User.FindFirst(type)?.Value;

        public int UserId =>
            int.TryParse(Claim("sub"), out var id) && id > 0 ? id : throw ApiException.Unauthorized();

        public string Role => Claim("role") ?? "Employee";

        public int? DeptId => int.TryParse(Claim("dept_id"), out var d) ? d : null;

        public string? Name => Claim("name");

        public string Token
        {
            get
            {
                var header = Ctx.Request.Headers.Authorization.ToString();
                return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                    ? header["Bearer ".Length..].Trim()
                    : throw ApiException.Unauthorized();
            }
        }
    }
}
