using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize]
    public class AccountController : Controller
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;

        public AccountController(SignInManager<ApplicationUser> signInManager, UserManager<ApplicationUser> userManager)
        {
            _signInManager = signInManager;
            _userManager = userManager;
        }

        private async Task<IActionResult> RolBazliYonlendirAsync(ApplicationUser user)
        {
            if (user.SifreDegistirmeli)
                return RedirectToAction("SifreDegistir");

            var roller = await _userManager.GetRolesAsync(user);

            if (roller.Contains("Dekanlik") || roller.Contains("Admin"))
                return RedirectToAction("Index", "Dekanlik");

            if (roller.Contains("BolumBaskani"))
                return RedirectToAction("Index", "BolumYonetim");

            return RedirectToAction("Index", "Dersler");
        }

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> Login()
        {
            if (User.Identity != null && User.Identity.IsAuthenticated)
            {
                var mevcutUser = await _userManager.GetUserAsync(User);
                if (mevcutUser != null)
                    return await RolBazliYonlendirAsync(mevcutUser);
            }

            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> Login(string email, string sifre)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(sifre))
            {
                ViewBag.Hata = "Lütfen e-posta/personel no ve şifrenizi giriniz.";
                return View();
            }

            var girisMetni = email.Trim();
            var user = await _userManager.FindByEmailAsync(girisMetni)
                       ?? await _userManager.Users.FirstOrDefaultAsync(u => u.PersonelNo == girisMetni);

            if (user == null)
            {
                ViewBag.Hata = "Geçersiz kullanıcı bilgisi veya şifre!";
                return View();
            }

            var sifreKontrol = await _signInManager.CheckPasswordSignInAsync(user, sifre, lockoutOnFailure: false);
            if (!sifreKontrol.Succeeded)
            {
                ViewBag.Hata = "Geçersiz kullanıcı bilgisi veya şifre!";
                return View();
            }

            var roller = await _userManager.GetRolesAsync(user);
            if (roller.Count == 0)
            {
                ViewBag.Hata = "Hesabınız henüz Bölüm Başkanlığı tarafından onaylanmamış (rol atanmamış).";
                return View();
            }

            await _signInManager.SignInAsync(user, isPersistent: false);

            if (user.SifreDegistirmeli)
                return RedirectToAction("SifreDegistir");

            return await RolBazliYonlendirAsync(user);
        }

        [HttpGet]
        public IActionResult SifreDegistir()
        {
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> SifreDegistir(string mevcutSifre, string yeniSifre, string yeniSifreTekrar)
        {
            if (string.IsNullOrWhiteSpace(mevcutSifre) || string.IsNullOrWhiteSpace(yeniSifre) || yeniSifre != yeniSifreTekrar)
            {
                ViewBag.Hata = "Mevcut şifreyi doğru girin ve yeni şifrelerin eşleştiğinden emin olun.";
                return View();
            }

            if (mevcutSifre == yeniSifre)
            {
                ViewBag.Hata = "Yeni şifreniz geçici/mevcut şifrenizle aynı olamaz.";
                return View();
            }

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return RedirectToAction("Login");

            var sonuc = await _userManager.ChangePasswordAsync(user, mevcutSifre, yeniSifre);
            if (sonuc.Succeeded)
            {
                user.SifreDegistirmeli = false;
                await _userManager.UpdateAsync(user);
                return await RolBazliYonlendirAsync(user);
            }

            ViewBag.Hata = string.Join(", ", sonuc.Errors.Select(e => e.Description));
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Login", "Account");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> Register(string adSoyad, string email, string sifre, string personelNo)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(sifre) || string.IsNullOrWhiteSpace(adSoyad))
            {
                ViewBag.Hata = "Lütfen tüm alanları eksiksiz doldurunuz.";
                return View();
            }

            var user = new ApplicationUser
            {
                UserName = email.Trim(),
                Email = email.Trim(),
                AdSoyad = adSoyad.Trim(),
                PersonelNo = string.IsNullOrWhiteSpace(personelNo) ? "1001" : personelNo.Trim(),
                SifreDegistirmeli = true
            };

            var result = await _userManager.CreateAsync(user, sifre);
            if (result.Succeeded)
            {
                TempData["Bilgi"] = "Kaydınız alındı. Bölüm Başkanlığı rol ataması yaptıktan sonra giriş yapabilirsiniz.";
                return RedirectToAction("Login");
            }

            ViewBag.Hata = string.Join(", ", result.Errors.Select(e => e.Description));
            return View();
        }
    }
}