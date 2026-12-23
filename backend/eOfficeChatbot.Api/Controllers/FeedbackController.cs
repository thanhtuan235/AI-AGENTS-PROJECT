using eOfficeChatbot.Api.Auth;
using eOfficeChatbot.Api.Common;
using eOfficeChatbot.Api.Data;
using eOfficeChatbot.Api.DTOs;
using eOfficeChatbot.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace eOfficeChatbot.Api.Controllers
{
    [ApiController]
    [Authorize]
    [Route("api/feedback")]
    public class FeedbackController : ControllerBase
    {
        private readonly ChatbotDbContext _db;
        private readonly ICurrentUser _user;

        public FeedbackController(ChatbotDbContext db, ICurrentUser user)
        {
            _db = db;
            _user = user;
        }

        // POST /api/feedback {session_id, message_id, rating (1|-1), comment?} -> {feedback_id}
        // Gửi lại cho cùng tin nhắn thì cập nhật đánh giá cũ.
        [HttpPost]
        public async Task<ActionResult<ApiResponse<FeedbackCreatedDto>>> Submit([FromBody] SubmitFeedbackRequest req)
        {
            if (req.Rating is not (1 or -1))
                throw ApiException.Validation("rating phải là 1 hoặc -1.");

            var userId = _user.UserId;

            // Tin phải thuộc phiên của chính user, và là tin trả lời của bot
            var message = await _db.ChatMessages
                .AsNoTracking()
                .Include(m => m.Session)
                .FirstOrDefaultAsync(m => m.Id == req.MessageId && m.SessionId == req.SessionId
                                          && m.Session!.UserId == userId);
            if (message == null)
                throw ApiException.NotFound("Không tìm thấy tin nhắn cần đánh giá.");
            if (message.Role != MessageRoles.Assistant)
                throw ApiException.Validation("Chỉ đánh giá được câu trả lời của trợ lý.");

            var feedback = await _db.Feedbacks
                .FirstOrDefaultAsync(f => f.MessageId == message.Id && f.UserId == userId);
            if (feedback == null)
            {
                feedback = new Feedback { SessionId = message.SessionId, MessageId = message.Id, UserId = userId };
                _db.Feedbacks.Add(feedback);
            }
            feedback.Rating = req.Rating;
            feedback.Comment = string.IsNullOrWhiteSpace(req.Comment) ? null : req.Comment.Trim();
            feedback.CreatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync();
            return Ok(ApiResponse<FeedbackCreatedDto>.Ok(new FeedbackCreatedDto(feedback.Id)));
        }
    }
}
