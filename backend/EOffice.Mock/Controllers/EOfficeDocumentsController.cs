using System.Text.Json;
using EOffice.Mock.Common;
using EOffice.Mock.Data;
using EOffice.Mock.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace EOffice.Mock.Controllers
{
    /// <summary>D1 & D2 – API nội bộ phục vụ Ingestion pipeline của AI Service (xác thực X-Service-Key).</summary>
    [ApiController]
    [AllowAnonymous]
    [ServiceKeyAuth]
    [CamelCaseJson]
    [Route("api/eoffice/documents")]
    public class EOfficeDocumentsController : ControllerBase
    {
        private static readonly JsonSerializerOptions CamelJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly FileExtensionContentTypeProvider ContentTypeProvider = CreateContentTypeProvider();

        private readonly EOfficeMockDbContext _db;
        private readonly IConfiguration _cfg;

        public EOfficeDocumentsController(EOfficeMockDbContext db, IConfiguration cfg)
        {
            _db = db;
            _cfg = cfg;
        }

        // D1: GET /api/eoffice/documents?usageStatus=Active
        [HttpGet]
        public async Task<IActionResult> ListDocuments([FromQuery] string? usageStatus = "Active", CancellationToken ct = default)
        {
            var effectiveStatus = string.IsNullOrWhiteSpace(usageStatus) ? "Active" : usageStatus.Trim();

            var query = _db.Documents
                .AsNoTracking()
                .Include(d => d.Category)
                .Include(d => d.IssuedByDepartment)
                .Include(d => d.DocumentRoleAccesses).ThenInclude(dra => dra.Role)
                .Include(d => d.DocumentDepartmentAccesses).ThenInclude(dda => dda.Department)
                .AsQueryable();

            if (!effectiveStatus.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(d => d.Status == effectiveStatus);
            }

            var docs = await query
                .OrderBy(d => d.DocumentID)
                .ToListAsync(ct);

            var items = docs.Select(d =>
            {
                var fileName = !string.IsNullOrWhiteSpace(d.FileName)
                    ? d.FileName
                    : Path.GetFileName(d.FileUrl);

                return new EOfficeDocumentDto(
                    DocumentId: d.DocumentID,
                    DocumentCode: string.IsNullOrWhiteSpace(d.DocumentCode) ? $"DOC-{d.DocumentID}" : d.DocumentCode,
                    Title: d.Title,
                    DocumentType: d.DocumentType,
                    Category: d.Category?.CategoryName ?? string.Empty,
                    Version: d.Version,
                    EffectiveDate: DateTime.SpecifyKind(d.EffectiveDate, DateTimeKind.Utc),
                    ExpiryDate: d.ExpiryDate.HasValue ? DateTime.SpecifyKind(d.ExpiryDate.Value, DateTimeKind.Utc) : null,
                    IssuingDepartment: !string.IsNullOrWhiteSpace(d.IssuingUnit)
                        ? d.IssuingUnit
                        : d.IssuedByDepartment?.DepartmentName ?? string.Empty,
                    AccessLevel: d.AccessLevel,
                    AllowedRoles: d.DocumentRoleAccesses
                        .Where(dra => dra.Role != null)
                        .Select(dra => dra.Role!.RoleCode)
                        .Distinct()
                        .ToList(),
                    AllowedDepartments: d.DocumentDepartmentAccesses
                        .Where(dda => dda.Department != null)
                        .Select(dda => dda.Department!.DepartmentCode)
                        .Distinct()
                        .ToList(),
                    FileName: fileName,
                    FileUrl: $"/api/eoffice/documents/{d.DocumentID}/file"
                );
            }).ToList();

            return Ok(ApiResponse<List<EOfficeDocumentDto>>.Ok(items));
        }

        // D2: GET /api/eoffice/documents/{documentId}/file
        [HttpGet("{documentId:int}/file")]
        public async Task<IActionResult> DownloadDocumentFile(int documentId, CancellationToken ct = default)
        {
            var doc = await _db.Documents
                .AsNoTracking()
                .FirstOrDefaultAsync(d => d.DocumentID == documentId, ct);

            if (doc == null)
                return CamelNotFound($"Không tìm thấy văn bản mã #{documentId}.");

            var fileName = !string.IsNullOrWhiteSpace(doc.FileName)
                ? doc.FileName
                : Path.GetFileName(doc.FileUrl);

            if (string.IsNullOrWhiteSpace(fileName))
                return CamelNotFound($"Văn bản #{documentId} chưa có tệp đính kèm.");

            var dataRoot = DbSeeder.ResolveDataRoot(_cfg);
            var fullPath = Path.GetFullPath(Path.Combine(dataRoot, "documents", fileName));
            var allowedDir = Path.GetFullPath(Path.Combine(dataRoot, "documents"));

            // Chặn path traversal & kiểm tra tồn tại trên đĩa
            if (!fullPath.StartsWith(allowedDir, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(fullPath))
                return CamelNotFound($"Không tìm thấy tệp gốc '{fileName}' của văn bản #{documentId}.");

            if (!ContentTypeProvider.TryGetContentType(fileName, out var contentType))
                contentType = "application/octet-stream";

            return PhysicalFile(fullPath, contentType, fileName);
        }

        private IActionResult CamelNotFound(string message)
        {
            return new ContentResult
            {
                StatusCode = 404,
                ContentType = "application/json; charset=utf-8",
                Content = JsonSerializer.Serialize(ApiResponse<object>.Fail(ErrorCodes.NotFound, message), CamelJson)
            };
        }

        private static FileExtensionContentTypeProvider CreateContentTypeProvider()
        {
            var provider = new FileExtensionContentTypeProvider();
            provider.Mappings[".pdf"] = "application/pdf";
            provider.Mappings[".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
            provider.Mappings[".doc"] = "application/msword";
            provider.Mappings[".txt"] = "text/plain; charset=utf-8";
            return provider;
        }
    }
}