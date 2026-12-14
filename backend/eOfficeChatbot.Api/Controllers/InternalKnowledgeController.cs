using System.Text.Json;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.Data;
using eOfficeChatbot.Api.DTOs;
using eOfficeChatbot.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace eOfficeChatbot.Api.Controllers
{
    /// <summary>I5 & I6 – Lưu kết quả lập chỉ mục và cập nhật trạng thái Ingestion (X-Service-Key).</summary>
    [ApiController]
    [AllowAnonymous]
    [ServiceKeyAuth]
    [CamelCaseJson]
    [Route("internal/knowledge")]
    public class InternalKnowledgeController : ControllerBase
    {
        private static readonly JsonSerializerOptions CamelJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly ChatbotDbContext _db;

        public InternalKnowledgeController(ChatbotDbContext db) => _db = db;

        // I6: PATCH /internal/knowledge/{documentId}/status
        [HttpPatch("{documentId:int}/status")]
        public async Task<IActionResult> UpdateStatus(
            int documentId,
            [FromBody] UpdateKnowledgeStatusRequest req,
            CancellationToken ct = default)
        {
            if (documentId <= 0)
                return CamelBadRequest("documentId phải lớn hơn 0.");

            if (req == null || string.IsNullOrWhiteSpace(req.Version))
                return CamelBadRequest("Thiếu trường bắt buộc: version.");

            if (!TryNormalizeStatus(req.Status, out var normalizedStatus))
                return CamelBadRequest("Trạng thái không hợp lệ. Chỉ chấp nhận 'Indexing' hoặc 'Failed'.");

            var version = req.Version.Trim();
            var now = DateTime.UtcNow;

            var doc = await _db.KnowledgeDocuments
                .FirstOrDefaultAsync(d => d.SourceDocumentId == documentId && d.Version == version, ct);

            if (doc == null)
            {
                doc = new KnowledgeDocument
                {
                    SourceDocumentId = documentId,
                    Title = $"Document #{documentId}",
                    Version = version,
                    AccessLevel = "Internal",
                    IndexStatus = normalizedStatus,
                    IndexError = normalizedStatus == "Failed" ? Truncate(req.Error?.Trim(), 1000) : null,
                    LastSyncedAt = now
                };
                _db.KnowledgeDocuments.Add(doc);
            }
            else
            {
                doc.IndexStatus = normalizedStatus;
                doc.IndexError = normalizedStatus == "Failed" ? Truncate(req.Error?.Trim(), 1000) : null;
                doc.LastSyncedAt = now;
            }

            // Lưu ý: khi status = "Failed", không xóa hoặc tắt IsActive của các DocumentChunks cũ
            await _db.SaveChangesAsync(ct);

            return Ok(ApiResponse<UpdateKnowledgeStatusResponse>.Ok(
                new UpdateKnowledgeStatusResponse(doc.KnowledgeDocId, doc.IndexStatus)));
        }

        // I5: POST /internal/knowledge/chunks
        [HttpPost("chunks")]
        public async Task<IActionResult> UpsertChunks(
            [FromBody] UpsertKnowledgeChunksRequest req,
            CancellationToken ct = default)
        {
            if (req == null || req.DocumentId <= 0 || string.IsNullOrWhiteSpace(req.Version))
                return CamelBadRequest("Thiếu documentId hoặc version hợp lệ.");

            var version = req.Version.Trim();

            // Kiểm tra hợp lệ toàn bộ metadata & chunks; nếu lỗi -> chuyển Failed, giữ chunk cũ, trả 400
            if (!ValidateChunksPayload(req, out var accessLevel, out var validationError))
            {
                await MarkDocumentFailedAsync(req.DocumentId, version, req.Metadata, validationError!, ct);
                return CamelBadRequest(validationError!);
            }

            var now = DateTime.UtcNow;
            var meta = req.Metadata!;
            var roles = (req.Access?.Roles ?? new List<string>())
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var departments = (req.Access?.Departments ?? new List<string>())
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Select(d => d.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var roleScopeStr = roles.Count > 0 ? string.Join(';', roles) : null;
            var deptScopeStr = departments.Count > 0 ? string.Join(';', departments) : null;

            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                // 1. Upsert KnowledgeDocument cho (SourceDocumentId, Version)
                var doc = await _db.KnowledgeDocuments
                    .Include(d => d.AccessScopes)
                    .FirstOrDefaultAsync(d => d.SourceDocumentId == req.DocumentId && d.Version == version, ct);

                if (doc == null)
                {
                    doc = new KnowledgeDocument
                    {
                        SourceDocumentId = req.DocumentId,
                        Version = version
                    };
                    _db.KnowledgeDocuments.Add(doc);
                }

                doc.DocumentCode = meta.DocumentCode?.Trim() ?? string.Empty;
                doc.Title = meta.Title.Trim();
                doc.DocumentType = meta.DocumentType?.Trim() ?? string.Empty;
                doc.Category = meta.Category?.Trim() ?? string.Empty;
                doc.EffectiveDate = meta.EffectiveDate.HasValue
                    ? DateTime.SpecifyKind(meta.EffectiveDate.Value, DateTimeKind.Utc)
                    : null;
                doc.ExpiryDate = meta.ExpiryDate.HasValue
                    ? DateTime.SpecifyKind(meta.ExpiryDate.Value, DateTimeKind.Utc)
                    : null;
                doc.IssuingUnit = meta.IssuingUnit?.Trim();
                doc.AccessLevel = accessLevel;
                doc.SourceUrl = meta.SourceUrl?.Trim();
                doc.ChunkCount = req.Chunks.Count;
                doc.IndexStatus = "Indexed";
                doc.IndexError = null;
                doc.LastIndexedAt = now;
                doc.LastSyncedAt = now;

                await _db.SaveChangesAsync(ct);

                // 2. Cập nhật phạm vi truy cập (KnowledgeDocumentAccess)
                _db.KnowledgeDocumentAccesses.RemoveRange(doc.AccessScopes);
                foreach (var role in roles)
                {
                    _db.KnowledgeDocumentAccesses.Add(new KnowledgeDocumentAccess
                    {
                        KnowledgeDocId = doc.KnowledgeDocId,
                        ScopeType = "Role",
                        ScopeValue = role
                    });
                }
                foreach (var dept in departments)
                {
                    _db.KnowledgeDocumentAccesses.Add(new KnowledgeDocumentAccess
                    {
                        KnowledgeDocId = doc.KnowledgeDocId,
                        ScopeType = "Department",
                        ScopeValue = dept
                    });
                }

                // 3. Ngưng hiệu lực chunk của các phiên bản cũ cùng SourceDocumentId
                var oldDocIds = await _db.KnowledgeDocuments
                    .Where(d => d.SourceDocumentId == req.DocumentId && d.KnowledgeDocId != doc.KnowledgeDocId)
                    .Select(d => d.KnowledgeDocId)
                    .ToListAsync(ct);

                if (oldDocIds.Count > 0)
                {
                    await _db.DocumentChunks
                        .Where(c => oldDocIds.Contains(c.KnowledgeDocId) && c.IsActive)
                        .ExecuteUpdateAsync(s => s.SetProperty(c => c.IsActive, false), ct);
                }

                // 4. Thay thế chunk của phiên bản hiện tại & lưu VECTOR(1024)
                await _db.DocumentChunks
                    .Where(c => c.KnowledgeDocId == doc.KnowledgeDocId)
                    .ExecuteDeleteAsync(ct);

                var orderedInputs = req.Chunks.OrderBy(c => c.ChunkIndex).ToList();
                var entities = orderedInputs.Select(c => new DocumentChunk
                {
                    KnowledgeDocId = doc.KnowledgeDocId,
                    ChunkIndex = c.ChunkIndex,
                    Content = c.Content.Trim(),
                    TokenCount = c.TokenCount,
                    DocVersion = version,
                    AccessLevel = accessLevel,
                    RoleScope = roleScopeStr,
                    DepartmentScope = deptScopeStr,
                    IsActive = true,
                    CreatedAt = now
                }).ToList();

                _db.DocumentChunks.AddRange(entities);
                await _db.SaveChangesAsync(ct);

                for (var i = 0; i < entities.Count; i++)
                {
                    var vecJson = VectorHelper.ToSqlVectorJson(orderedInputs[i].Embedding);
                    await _db.Database.ExecuteSqlRawAsync(
                        "UPDATE [DocumentChunks] SET [Embedding] = CAST({0} AS VECTOR(1024)) WHERE [ChunkId] = {1}",
                        new object[] { vecJson, entities[i].ChunkId },
                        ct);
                }

                await tx.CommitAsync(ct);

                return Ok(ApiResponse<UpsertKnowledgeChunksResponse>.Ok(
                    new UpsertKnowledgeChunksResponse(doc.KnowledgeDocId, entities.Count, doc.IndexStatus)));
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        }

        private async Task MarkDocumentFailedAsync(
            int sourceDocId,
            string version,
            KnowledgeMetadataDto? meta,
            string error,
            CancellationToken ct)
        {
            var now = DateTime.UtcNow;
            var doc = await _db.KnowledgeDocuments
                .FirstOrDefaultAsync(d => d.SourceDocumentId == sourceDocId && d.Version == version, ct);

            if (doc == null)
            {
                doc = new KnowledgeDocument
                {
                    SourceDocumentId = sourceDocId,
                    DocumentCode = meta?.DocumentCode?.Trim() ?? string.Empty,
                    Title = !string.IsNullOrWhiteSpace(meta?.Title) ? meta.Title.Trim() : $"Document #{sourceDocId}",
                    DocumentType = meta?.DocumentType?.Trim() ?? string.Empty,
                    Category = meta?.Category?.Trim() ?? string.Empty,
                    Version = version,
                    AccessLevel = "Internal",
                    IndexStatus = "Failed",
                    IndexError = Truncate(error, 1000),
                    LastSyncedAt = now
                };
                _db.KnowledgeDocuments.Add(doc);
            }
            else
            {
                doc.IndexStatus = "Failed";
                doc.IndexError = Truncate(error, 1000);
                doc.LastSyncedAt = now;
            }

            await _db.SaveChangesAsync(ct);
        }

        private static bool ValidateChunksPayload(
            UpsertKnowledgeChunksRequest req,
            out string normalizedAccessLevel,
            out string? error)
        {
            normalizedAccessLevel = "Internal";

            if (req.Metadata == null || string.IsNullOrWhiteSpace(req.Metadata.Title))
            {
                error = "Thiếu metadata.title bắt buộc.";
                return false;
            }

            if (!VectorHelper.TryNormalizeAccessLevel(req.Metadata.AccessLevel, out normalizedAccessLevel))
            {
                error = "metadata.accessLevel không hợp lệ (chấp nhận Public, Internal, Department, Restricted).";
                return false;
            }

            if (req.Chunks == null || req.Chunks.Count == 0)
            {
                error = "Danh sách chunks không được rỗng.";
                return false;
            }

            var seenIndices = new HashSet<int>();
            for (var i = 0; i < req.Chunks.Count; i++)
            {
                var c = req.Chunks[i];
                if (c.ChunkIndex < 0 || !seenIndices.Add(c.ChunkIndex))
                {
                    error = $"chunks[{i}].chunkIndex không hợp lệ hoặc bị trùng ({c.ChunkIndex}).";
                    return false;
                }

                if (string.IsNullOrWhiteSpace(c.Content))
                {
                    error = $"chunks[{i}].content không được để trống.";
                    return false;
                }

                if (c.TokenCount < 0)
                {
                    error = $"chunks[{i}].tokenCount không được âm.";
                    return false;
                }

                if (!VectorHelper.IsValidVector(c.Embedding, out var vecErr))
                {
                    error = $"chunks[{i}]: {vecErr}";
                    return false;
                }
            }

            error = null;
            return true;
        }

        private static bool TryNormalizeStatus(string? raw, out string normalized)
        {
            if (string.Equals(raw?.Trim(), "Indexing", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "Indexing";
                return true;
            }
            if (string.Equals(raw?.Trim(), "Failed", StringComparison.OrdinalIgnoreCase))
            {
                normalized = "Failed";
                return true;
            }
            normalized = string.Empty;
            return false;
        }

        private static string? Truncate(string? value, int maxLen) =>
            string.IsNullOrEmpty(value) ? value : (value.Length <= maxLen ? value : value[..maxLen]);

        private IActionResult CamelBadRequest(string message)
        {
            return new ContentResult
            {
                StatusCode = 400,
                ContentType = "application/json; charset=utf-8",
                Content = JsonSerializer.Serialize(ApiResponse<object>.Fail(ErrorCodes.ValidationError, message), CamelJson)
            };
        }
    }
}