using System.Text;
using System.Text.Json;
using eOfficeChatbot.Api.Auth;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.Data;
using eOfficeChatbot.Api.EOffice;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

// 0. Nạp .env chung ở thư mục gốc repo (JWT_KEY, ConnectionStrings__ChatbotDb, ...) trước khi đọc cấu hình
DotEnv.Load();

var builder = WebApplication.CreateBuilder(args);
var cfg = builder.Configuration;

// 1. ChatbotDb
var connStr = cfg.GetConnectionString("ChatbotDb")
    ?? throw new InvalidOperationException("Thiếu ConnectionStrings:ChatbotDb (đặt ConnectionStrings__ChatbotDb trong .env hoặc user-secrets).");
builder.Services.AddDbContext<ChatbotDbContext>(o => o.UseSqlServer(connStr));

// 2. JWT – cùng khóa, issuer, audience với eOffice Mock. Ưu tiên Jwt:* (user-secrets), sau đó JWT_* (.env)
var jwtKey = cfg["Jwt:Key"] ?? cfg["JWT_KEY"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("JWT_KEY chưa cấu hình hoặc ngắn hơn 32 byte.");
var jwtIssuer = cfg["Jwt:Issuer"] ?? cfg["JWT_ISSUER"] ?? "eoffice-mock";
var jwtAudience = cfg["Jwt:Audience"] ?? cfg["JWT_AUDIENCE"] ?? "eoffice-chatbot";

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;   // giữ nguyên "sub", "role", "name", "dept_id"
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
            NameClaimType = "name",
            RoleClaimType = "role"
        };
        // 401/403 cũng trả theo định dạng chung thay vì body rỗng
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

// Mặc định mọi endpoint đều cần đăng nhập; ngoại lệ đánh dấu [AllowAnonymous] / .AllowAnonymous()
builder.Services.AddAuthorization(o =>
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

// B5 – adapter gọi eOffice Mock (forward token người dùng)
var eofficeUrl = cfg["EOffice:BaseUrl"] ?? cfg["EOFFICE_MOCK_URL"] ?? "http://localhost:5200";
builder.Services.AddHttpClient<EOfficeClient>(c =>
{
    c.BaseAddress = new Uri(eofficeUrl);
    c.Timeout = TimeSpan.FromSeconds(10);
});

// 3. CORS: chỉ Angular. AI Service gọi server-to-server nên không cần CORS.
var origins = cfg.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? new[] { "http://localhost:4200" };
builder.Services.AddCors(o => o.AddPolicy("Frontend", p =>
    p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()));

// 4. Controllers: JSON snake_case; lỗi model binding -> VALIDATION_ERROR theo định dạng chung
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower)
    .ConfigureApiBehaviorOptions(o =>
    {
        o.InvalidModelStateResponseFactory = ctx =>
        {
            var first = ctx.ModelState
                .Where(kv => kv.Value?.Errors.Count > 0)
                .Select(kv => (Key: kv.Key, Error: kv.Value!.Errors[0]))
                .FirstOrDefault();
            var msg = !string.IsNullOrWhiteSpace(first.Error?.ErrorMessage) && first.Error.Exception == null
                ? first.Error.ErrorMessage
                : string.IsNullOrEmpty(first.Key) ? "Dữ liệu không hợp lệ." : $"Dữ liệu không hợp lệ: {first.Key}";
            return new BadRequestObjectResult(ApiResponse<object>.Fail(ErrorCodes.ValidationError, msg));
        };
    });

// 5. Swagger có nút Authorize
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "eOffice Chatbot Backend", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Dán access_token lấy từ POST /auth/login của eOffice Mock (không gõ chữ Bearer)."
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

// 6. Tự áp migration khi khởi động
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<ChatbotDbContext>().Database.Migrate();
}

app.UseMiddleware<ExceptionMiddleware>();

// 404/405 không có body (sai route, sai method) -> định dạng chung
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

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

app.Run();
