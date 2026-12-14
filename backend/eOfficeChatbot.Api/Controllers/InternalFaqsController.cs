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
    /// <summary>I7 – Nạp danh sách FAQ đã duyệt kèm embedding 1024 chiều (X-Service-Key).</summary>
    [ApiController]
    [AllowAnonymous]
    [ServiceKeyAuth]
    [CamelCaseJson]
    [Route("internal/faqs")]
    public class InternalFaqsController : ControllerBase
    {
        private static readonly JsonSerializerOptions CamelJson = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly ChatbotDbContext _db;

        public InternalFaqsController(ChatbotDbContext db) => _db = db;

        // I7: POST /internal/faqs/import
        [HttpPost("import")]
        public async Task<IActionResult> ImportFaqs(
            [FromBody] ImportFaqsRequest req,
            CancellationToken ct = default)
        {
            if (req?.Items == null || req.Items.Count == 0)
                return CamelBadRequest("Danh sách items không được để trống.");

            // Validate toàn bộ batch trước khi mở transaction
            var normalizedAccessLevels = new string[req.Items.Count];
            for (var i = 0; i < req.Items.Count; i++)
            {
                var item = req.Items[i];
                if (item == null || string.IsNullOrWhiteSpace(item.Question) || string.IsNullOrWhiteSpace(item.Answer))
                    return CamelBadRequest($"items[{i}] thiếu trường bắt buộc (question hoặc answer).");

                var rawLevel = string.IsNullOrWhiteSpace(item.AccessLevel) ? "Public" : item.AccessLevel;
                if (!VectorHelper.TryNormalizeAccessLevel(rawLevel, out var level))
                    return CamelBadRequest($"items[{i}].accessLevel không hợp lệ.");
                normalizedAccessLevels[i] = level;

                if (!VectorHelper.IsValidVector(item.Embedding, out var vecErr))
                    return CamelBadRequest($"items[{i}]: {vecErr}");

                if (item.Variants != null)
                {
                    for (var v = 0; v < item.Variants.Count; v++)
                    {
                        var variant = item.Variants[v];
                        if (variant == null || string.IsNullOrWhiteSpace(variant.Text))
                            return CamelBadRequest($"items[{i}].variants[{v}] thiếu trường text.");

                        if (!VectorHelper.IsValidVector(variant.Embedding, out var vErr))
                            return CamelBadRequest($"items[{i}].variants[{v}]: {vErr}");
                    }
                }
            }

            var now = DateTime.UtcNow;
            var created = 0;
            var updated = 0;

            await using var tx = await _db.Database.BeginTransactionAsync(ct);
            try
            {
                for (var i = 0; i < req.Items.Count; i++)
                {
                    var item = req.Items[i];
                    var question = item.Question.Trim();
                    var answer = item.Answer.Trim();
                    var topic = string.IsNullOrWhiteSpace(item.Topic) ? null : item.Topic.Trim();

                    var tags = (item.Tags ?? new List<string>())
                        .Where(t => !string.IsNullOrWhiteSpace(t))
                        .Select(t => t.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    var variants = (item.Variants ?? new List<FaqVariantInputDto>())
                        .Select(v => new FaqVariantInputDto
                        {
                            Text = v.Text.Trim(),
                            Embedding = v.Embedding
                        })
                        .ToList();

                    var variantsJson = JsonSerializer.Serialize(variants.Select(v => v.Text).ToList(), CamelJson);
                    var tagsJson = JsonSerializer.Serialize(tags, CamelJson);

                    // Tìm FAQ trùng câu hỏi chuẩn (trong cả DB và các item vừa thêm trong cùng batch)
                    var existing = _db.Faqs.Local
                        .FirstOrDefault(f => string.Equals(f.Question, question, StringComparison.OrdinalIgnoreCase))
                        ?? await _db.Faqs
                            .Include(f => f.Variants)
                            .FirstOrDefaultAsync(f => f.Question == question, ct);

                    if (existing == null)
                    {
                        existing = new Faq
                        {
                            Question = question,
                            Answer = answer,
                            Topic = topic,
                            TagsJson = tagsJson,
                            VariantsJson = variantsJson,
                            AccessLevel = normalizedAccessLevels[i],
                            Status = "Approved",
                            Version = 1,
                            CreatedAt = now,
                            UpdatedAt = now
                        };
                        _db.Faqs.Add(existing);
                        created++;
                    }
                    else
                    {
                        existing.Question = question;
                        existing.Answer = answer;
                        existing.Topic = topic;
                        existing.TagsJson = tagsJson;
                        existing.VariantsJson = variantsJson;
                        existing.AccessLevel = normalizedAccessLevels[i];
                        existing.Status = "Approved";
                        existing.Version += 1;
                        existing.UpdatedAt = now;

                        _db.FaqVariants.RemoveRange(existing.Variants);
                        updated++;
                    }

                    await _db.SaveChangesAsync(ct);

                    // Lưu VECTOR(1024) cho câu hỏi chuẩn
                    var faqVecJson = VectorHelper.ToSqlVectorJson(item.Embedding);
                    await _db.Database.ExecuteSqlRawAsync(
                        "UPDATE [Faqs] SET [Embedding] = CAST({0} AS VECTOR(1024)) WHERE [Id] = {1}",
                        new object[] { faqVecJson, existing.Id },
                        ct);

                    // Lưu FaqVariants kèm VECTOR(1024) cho từng biến thể
                    if (variants.Count > 0)
                    {
                        var variantEntities = variants.Select((v, idx) => new FaqVariant
                        {
                            FaqId = existing.Id,
                            VariantNo = idx + 1,
                            QuestionText = v.Text
                        }).ToList();

                        _db.FaqVariants.AddRange(variantEntities);
                        await _db.SaveChangesAsync(ct);

                        for (var vIdx = 0; vIdx < variantEntities.Count; vIdx++)
                        {
                            var varVecJson = VectorHelper.ToSqlVectorJson(variants[vIdx].Embedding);
                            await _db.Database.ExecuteSqlRawAsync(
                                "UPDATE [FaqVariants] SET [Embedding] = CAST({0} AS VECTOR(1024)) WHERE [Id] = {1}",
                                new object[] { varVecJson, variantEntities[vIdx].Id },
                                ct);
                        }
                    }
                }

                await tx.CommitAsync(ct);

                return Ok(ApiResponse<ImportFaqsResponse>.Ok(new ImportFaqsResponse(created, updated)));
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        }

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