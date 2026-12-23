using System.Text;
using System.Text.Json;
using EOffice.Mock.Common;
using EOffice.Mock.Data;
using EOffice.Mock.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

// 0. Nạp .env chung ở thư mục gốc repo (JWT_KEY, ConnectionStrings__EOfficeMockDb, ...)
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// 1. EOfficeMockDb
var connStr = cfg.GetConnectionString("EOfficeMockDb")
    ?? throw new InvalidOperationException("Thiếu ConnectionStrings:EOfficeMockDb (đặt ConnectionStrings__EOfficeMockDb trong .env).");
builder.Services.AddDbContext<EOfficeMockDbContext>(o =>
    o.UseSqlServer(connStr, sql => sql.EnableRetryOnFailure()));
var csb = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connStr);

Console.WriteLine($"Server: {csb.DataSource}");
Console.WriteLine($"Encrypt: {csb.Encrypt}");
Console.WriteLine($"TrustServerCertificate: {csb.TrustServerCertificate}");
Console.WriteLine($"User: {csb.UserID}");
// 2. JWT – Mock vừa ký token (AuthController) vừa kiểm token. Ưu tiên Jwt:* (user-secrets), sau đó JWT_* (.env)
var jwtKey = cfg["Jwt:Key"] ?? cfg["JWT_KEY"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("JWT_KEY chưa cấu hình hoặc ngắn hơn 32 byte.");
// AuthController đọc Jwt:Key / Jwt:Issuer / Jwt:Audience -> ghi lại để 2 nơi dùng cùng giá trị
cfg["Jwt:Key"] = jwtKey;
cfg["Jwt:Issuer"] ??= cfg["JWT_ISSUER"] ?? "eoffice-mock";
cfg["Jwt:Audience"] ??= cfg["JWT_AUDIENCE"] ?? "eoffice-chatbot";
if (cfg["Jwt:ExpireMinutes"] == null && cfg["JWT_EXPIRES_MIN"] != null)
    cfg["Jwt:ExpireMinutes"] = cfg["JWT_EXPIRES_MIN"];

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;   // giữ nguyên "sub", "role", "name", "dept_id"
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = cfg["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = cfg["Jwt:Audience"],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
            NameClaimType = "name",
            RoleClaimType = "role"
        };
        o.Events = new JwtBearerEvents
        {
            OnChallenge = async ctx =>
            {
                ctx.HandleResponse();
                var msg = ctx.AuthenticateFailure is SecurityTokenExpiredException
                    ? "Token đã hết hạn."
                    : "Phiên đăng nhập không hợp lệ.";
                await ErrorWriter.WriteAsync(ctx.HttpContext, 401, ErrorCodes.Unauthorized, msg);
            },
            OnForbidden = ctx => ErrorWriter.WriteAsync(ctx.HttpContext, 403, ErrorCodes.PermissionDenied,
                "Bạn không có quyền thực hiện thao tác này.")
        };
    });

// Mặc định mọi endpoint cần đăng nhập; /auth/login và /api/health là ngoại lệ
builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// 3. CORS: chỉ Angular (đăng nhập từ trình duyệt). Chatbot Backend gọi server-to-server.
var origins = cfg.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? new[] { "http://localhost:4200" };
builder.Services.AddCors(o => o.AddPolicy("Frontend", p =>
    p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

// 4. Controllers: JSON snake_case; lỗi model binding -> VALIDATION_ERROR
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower)
    .ConfigureApiBehaviorOptions(o =>
    {
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var key = ctx.ModelState.FirstOrDefault(kv => kv.Value?.Errors.Count > 0).Key;
            var msg = string.IsNullOrEmpty(key) ? "Dữ liệu không hợp lệ." : $"Dữ liệu không hợp lệ: {key}";
            return new BadRequestObjectResult(ApiResponse<object>.Fail(ErrorCodes.ValidationError, msg));
        };
    });

// 5. Swagger có nút Authorize
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "EOffice Mock API",
        Version = "v1",
        Description = "Giả lập nghiệp vụ eOffice & cấp phát JWT cho Phase 0"
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Dán access_token (không gõ chữ Bearer phía trước)."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
    c.AddSecurityDefinition("ServiceKey", new OpenApiSecurityScheme
    {
        Name = "X-Service-Key",
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Khóa dịch vụ nội bộ (SERVICE_KEY trong .env)"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "ServiceKey" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// 6. Migration + seed dữ liệu mẫu khi khởi động
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<EOfficeMockDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");
    DbSeeder.Seed(db, app.Configuration, logger);
}

app.UseMiddleware<ExceptionMiddleware>();

app.UseStatusCodePages(async ctx =>
{
    var res = ctx.HttpContext.Response;
    if (res.ContentLength is null or 0 && string.IsNullOrEmpty(res.ContentType))
    {
        var status = res.StatusCode;
        var msg = status == 404 ? "Không tìm thấy tài nguyên." : "Yêu cầu không hợp lệ.";
        await ErrorWriter.WriteAsync(ctx.HttpContext, status, ErrorCodes.FromStatus(status), msg);
    }
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// File biểu mẫu tải về: wwwroot/forms/*.docx (link trả ở GET /eoffice/forms/{type})
app.UseStaticFiles();

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

app.Run();
