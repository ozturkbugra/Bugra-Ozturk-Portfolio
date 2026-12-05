using Microsoft.AspNetCore.Mvc;
using BugraOzturkPortfolio.Business.Abstract;

namespace BugraOzturkPortfolio.Web.ViewComponents
{
    public class ContactViewComponent : ViewComponent
    {
        private readonly IAboutService _aboutService;

        public ContactViewComponent(IAboutService aboutService)
        {
            _aboutService = aboutService;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var aboutData = await _aboutService.GetAboutDataAsync();

            var (question, answer) = GenerateChallenge();
            HttpContext.Session.SetInt32("CaptchaResult", answer);
            HttpContext.Session.SetString("ContactFormLoadedAt", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());

            ViewBag.CaptchaQuestion = question;
            return View(aboutData);
        }

        private static (string Question, int Answer) GenerateChallenge()
        {
            var rand = Random.Shared;
            int opType = rand.Next(0, 3);
            int num1, num2;

            return opType switch
            {
                0 => (num1 = rand.Next(2, 15)) switch
                {
                    _ => ($"{num1} + {(num2 = rand.Next(2, 15))}", num1 + num2)
                },
                1 => (num1 = rand.Next(8, 20), num2 = rand.Next(1, 8)) switch
                {
                    _ => ($"{num1} - {num2}", num1 - num2)
                },
                _ => (num1 = rand.Next(2, 9), num2 = rand.Next(2, 6)) switch
                {
                    _ => ($"{num1} × {num2}", num1 * num2)
                }
            };
        }
    }
}
