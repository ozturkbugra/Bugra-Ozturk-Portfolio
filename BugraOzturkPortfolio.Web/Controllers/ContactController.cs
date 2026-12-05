using BugraOzturkPortfolio.Business.Abstract;
using BugraOzturkPortfolio.Entities.Concrete;
using BugraOzturkPortfolio.Web.Hubs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;

namespace BugraOzturkPortfolio.Web.Controllers
{
    public class ContactController : Controller
    {
        private readonly IContactMessageService _messageService;
        private readonly IHubContext<MessageHub> _hubContext;

        public ContactController(IContactMessageService messageService, IHubContext<MessageHub> hubContext)
        {
            _messageService = messageService;
            _hubContext = hubContext;
        }

        [HttpGet("iletisim")]
        public IActionResult Index()
        {
            ViewData["Title"] = "İletişim";
            return View();
        }

        [HttpPost("Contact/SendMessage")]
        [EnableRateLimiting("ContactFormPolicy")]
        public async Task<IActionResult> SendMessage(ContactMessage model, [FromForm] int? UserCaptchaAnswer, [FromForm] string? Website)
        {
            // 1. Honeypot kontrolü
            if (!string.IsNullOrWhiteSpace(Website))
            {
                return Json(new { success = false, message = "Güvenlik doğrulaması başarısız!" });
            }

            // 2. Minimum form doldurma süresi kontrolü (3 saniye)
            var loadedAtStr = HttpContext.Session.GetString("ContactFormLoadedAt");
            if (long.TryParse(loadedAtStr, out long loadedAt))
            {
                long elapsed = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - loadedAt;
                if (elapsed < 3)
                {
                    return Json(new { success = false, message = "Lütfen formu göndermeden önce birkaç saniye bekleyiniz." });
                }
            }

            // 3. Tek kullanımlık matematiksel Captcha kontrolü
            int? correctResult = HttpContext.Session.GetInt32("CaptchaResult");
            var (nextQuestion, nextAnswer) = GenerateNextChallenge();
            HttpContext.Session.SetInt32("CaptchaResult", nextAnswer);

            if (correctResult == null || UserCaptchaAnswer == null || UserCaptchaAnswer != correctResult)
            {
                return Json(new
                {
                    success = false,
                    message = "Bot doğrulaması başarısız! Yeni işlemi kontrol ediniz.",
                    newQuestion = nextQuestion
                });
            }

            try
            {
                model.IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
                model.UserAgent = Request.Headers["User-Agent"].ToString();

                var result = await _messageService.AddMessageAsync(model);

                if (result.Success)
                {
                    HttpContext.Session.SetString("ContactFormLoadedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
                    await _hubContext.Clients.All.SendAsync("ReceiveNewMessage", new
                    {
                        id = model.Id,
                        fullName = model.FullName,
                        subject = model.Subject,
                        createdDate = DateTime.UtcNow.ToLocalTime().ToString("dd.MM HH:mm")
                    });
                }

                return Json(new { success = result.Success, message = result.Message, newQuestion = nextQuestion });
            }
            catch (Exception)
            {
                return Json(new { success = false, message = "Mesaj iletilirken sistemsel bir hata oluştu!", newQuestion = nextQuestion });
            }
        }

        private static (string Question, int Answer) GenerateNextChallenge()
        {
            var rand = Random.Shared;
            int opType = rand.Next(0, 3);
            return opType switch
            {
                0 => (rand.Next(2, 15), rand.Next(2, 15)) switch { var (a, b) => ($"{a} + {b}", a + b) },
                1 => (rand.Next(8, 20), rand.Next(1, 8)) switch { var (a, b) => ($"{a} - {b}", a - b) },
                _ => (rand.Next(2, 9), rand.Next(2, 6)) switch { var (a, b) => ($"{a} × {b}", a * b) }
            };
        }
    }
}
