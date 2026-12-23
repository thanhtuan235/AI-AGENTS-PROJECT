using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using EOffice.Mock.Data;
using EOffice.Mock.DTOs;
using EOffice.Mock.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace EOffice.Mock.Controllers
{
    [Route("auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly EOfficeMockDbContext _context;
        private readonly IConfiguration _config;

        public AuthController(EOfficeMockDbContext context, IConfiguration config)
        {
            _context = context;
            _config = config;
        }

        public record LoginRequest(string Username, string Password);

        /// <summary>JSON snake_case: { username, password, full_name, email, dept_id }.</summary>
        public record RegisterRequest(string? Username, string? Password, string? FullName, string? Email, int? DeptId);

        private const int MinPasswordLength = 8;
        private const int MaxPasswordBytes = 72; // BCrypt bỏ qua phần vượt quá 72 byte

        private static readonly Regex UsernamePattern = new(@"^[a-z0-9][a-z0-9._-]{2,49}\z");
        private static readonly Regex EmailPattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+\z");

        // POST: /auth/login
        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            {
                return BadRequest(ApiResponse<object>.Fail(
                    "VALIDATION_ERROR",
                    "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu."));
            }

            var user = await _context.Users
                .Include(u => u.Role)
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.Username == req.Username.Trim());

            if (user == null || string.IsNullOrEmpty(user.PasswordHash) ||
                !BCrypt.Net.BCrypt.Verify(req.Password, user.PasswordHash))
            {
                return Unauthorized(ApiResponse<object>.Fail(
                    "UNAUTHORIZED",
                    "Sai tên đăng nhập hoặc mật khẩu."));
            }

            if (!user.IsActive)
            {
                return StatusCode(403, ApiResponse<object>.Fail(
                    "PERMISSION_DENIED",
                    "Tài khoản của bạn đã bị vô hiệu hóa."));
            }

            var roleCode = user.Role?.RoleCode ?? "Employee";
            var expireMinutes = int.TryParse(_config["Jwt:ExpireMinutes"], out var mins) ? mins : 60;
            var jwtKey = _config["Jwt:Key"]
                ?? throw new InvalidOperationException("Chưa cấu hình Jwt:Key trong appsettings.json.");

            var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

            // Claims chuẩn theo hợp đồng JWT Phase 0
            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.UserID.ToString()),
                new Claim("name", user.FullName),
                new Claim("role", roleCode),
                new Claim("dept_id", user.DepartmentID.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(expireMinutes),
                signingCredentials: credentials
            );

            var accessToken = new JwtSecurityTokenHandler().WriteToken(token);

            return Ok(ApiResponse<object>.Ok(new
            {
                access_token = accessToken,
                token_type = "Bearer",
                expires_in = expireMinutes * 60,
                user = new
                {
                    id = user.UserID,               // theo hợp đồng: user:{id, name, role, dept_id}
                    username = user.Username,
                    name = user.FullName,
                    email = user.Email,
                    role = roleCode,
                    dept_id = user.DepartmentID,
                    dept_name = user.Department?.DepartmentName
                }
            }));
        }

        // GET: /auth/departments (danh sách phòng ban cho form đăng ký, chỉ trả mã và tên)
        [HttpGet("departments")]
        [AllowAnonymous]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = await _context.Departments
                .AsNoTracking()
                .OrderBy(d => d.DepartmentName)
                .Select(d => new { id = d.DepartmentID, code = d.DepartmentCode, name = d.DepartmentName })
                .ToListAsync();

            return Ok(ApiResponse<object>.Ok(departments));
        }

        // POST: /auth/register
        // Tài khoản tự đăng ký luôn có vai trò Employee; không nhận role từ client.
        [HttpPost("register")]
        [AllowAnonymous]
        public async Task<IActionResult> Register([FromBody] RegisterRequest req)
        {
            var username = (req.Username ?? string.Empty).Trim().ToLowerInvariant();
            var email = (req.Email ?? string.Empty).Trim().ToLowerInvariant();
            var password = req.Password ?? string.Empty;
            var nameParts = (req.FullName ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            if (!UsernamePattern.IsMatch(username))
                return Invalid("Tên đăng nhập dài 3–50 ký tự, chỉ gồm chữ không dấu, số và các ký tự . _ -");
            if (nameParts.Length < 2)
                return Invalid("Vui lòng nhập đầy đủ họ và tên.");
            // Tên Việt Nam: từ cuối là tên (FirstName), phần trước là họ và tên đệm (LastName)
            var firstName = nameParts[^1];
            var lastName = string.Join(' ', nameParts[..^1]);
            if (firstName.Length > 100 || lastName.Length > 100)
                return Invalid("Họ và tên quá dài.");
            if (email.Length > 200 || !EmailPattern.IsMatch(email))
                return Invalid("Email không hợp lệ.");
            if (password.Length < MinPasswordLength)
                return Invalid($"Mật khẩu phải có ít nhất {MinPasswordLength} ký tự.");
            if (Encoding.UTF8.GetByteCount(password) > MaxPasswordBytes)
                return Invalid("Mật khẩu quá dài.");

            var department = await _context.Departments.FirstOrDefaultAsync(d => d.DepartmentID == req.DeptId);
            if (department == null)
                return Invalid("Phòng ban không hợp lệ.");

            if (await _context.Users.AnyAsync(u => u.Username == username))
                return Invalid("Tên đăng nhập đã được sử dụng.");
            if (await _context.Users.AnyAsync(u => u.Email == email))
                return Invalid("Email đã được sử dụng.");

            var role = await _context.Roles.FirstOrDefaultAsync(r => r.RoleCode == "Employee")
                ?? throw new InvalidOperationException("Chưa seed vai trò Employee.");

            var user = new User
            {
                Username = username,
                FirstName = firstName,
                LastName = lastName,
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                IsActive = true,
                DepartmentID = department.DepartmentID,
                RoleID = role.RoleID
            };
            _context.Users.Add(user);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Hai yêu cầu cùng lúc: unique index Username/Email chặn yêu cầu đến sau
                _context.Entry(user).State = EntityState.Detached;
                if (!await _context.Users.AnyAsync(u => u.Username == username || u.Email == email))
                    throw;
                return Invalid("Tên đăng nhập hoặc email đã được sử dụng.");
            }

            return StatusCode(201, ApiResponse<object>.Ok(new
            {
                id = user.UserID,
                username = user.Username,
                name = user.FullName,
                email = user.Email,
                role = role.RoleCode,
                dept_id = department.DepartmentID,
                dept_name = department.DepartmentName
            }));
        }

        private IActionResult Invalid(string message) =>
            BadRequest(ApiResponse<object>.Fail("VALIDATION_ERROR", message));

        // GET: /auth/me (FE và AI Service dùng để kiểm tra token & lấy profile hiện tại)
        [HttpGet("me")]
        [Authorize]
        public async Task<IActionResult> GetCurrentUser()
        {
            var subClaim = User.FindFirstValue("sub");
            if (!int.TryParse(subClaim, out var userId))
            {
                return Unauthorized(ApiResponse<object>.Fail(
                    "UNAUTHORIZED",
                    "Token không chứa định danh người dùng hợp lệ."));
            }

            var user = await _context.Users
                .AsNoTracking()
                .Include(u => u.Role)
                .Include(u => u.Department)
                .FirstOrDefaultAsync(u => u.UserID == userId);

            if (user == null || !user.IsActive)
            {
                return Unauthorized(ApiResponse<object>.Fail(
                    "UNAUTHORIZED",
                    "Người dùng không tồn tại hoặc đã bị khóa."));
            }

            return Ok(ApiResponse<object>.Ok(new
            {
                user_id = user.UserID,
                username = user.Username,
                name = user.FullName,
                email = user.Email,
                role = user.Role?.RoleCode ?? "Employee",
                role_name = user.Role?.RoleName,
                dept_id = user.DepartmentID,
                dept_code = user.Department?.DepartmentCode,
                dept_name = user.Department?.DepartmentName
            }));
        }
    }
}