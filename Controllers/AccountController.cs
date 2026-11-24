using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Controllers
{
    [Authorize] // Bu controller içerisindeki tüm eylemler varsayılan olarak giriş zorunluluğu katar
    public class AccountController : Controller
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;

        public AccountController(SignInManager<ApplicationUser> signInManager, UserManager<ApplicationUser> UserManager)
        {
            _signInManager = signInManager;
            _userManager = UserManager;
        }

        [HttpGet]
        [AllowAnonymous] // Giriş yapmamış kullanıcılar bu sayfayı görebilsin
        public IActionResult Login()
        {
            // Zaten giriş yapmışsa direkt derslere yönlendir
            if (User.Identity.IsAuthenticated)
            {
                return RedirectToAction("Index", "Dersler");
            }
            return View();
        }

        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> Login(string email, string sifre)
        {
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(sifre))
            {
                ViewBag.Hata = "Lütfen e-posta ve şifrenizi giriniz.";
                return View();
            }

            // Kullanıcıyı e-posta (veya username) ile veritabanında buluyoruz
            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
            {
                ViewBag.Hata = "Geçersiz e-posta adresi veya şifre!";
                return View();
            }

            // Identity'nin güvenli SignInManager kütüphanesi ile şifre doğrulama ve çerez (cookie) oluşturma
            var result = await _signInManager.PasswordSignInAsync(user, sifre, isPersistent: false, lockoutOnFailure: false);

            if (result.Succeeded)
            {
                // Giriş başarılı, dersler paneline yönlendir
                return RedirectToAction("Index", "Dersler");
            }

            ViewBag.Hata = "Geçersiz e-posta adresi veya şifre!";
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            // Oturumu ve çerezleri temizle
            await _signInManager.SignOutAsync();
            return RedirectToAction("Login", "Account");
        }

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return View();
        }
        // KAYIT OL SAYFASI (GET)
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            return View();
        }

        // KAYIT OL İŞLEMİ (POST)
        [HttpPost]
        [AllowAnonymous]
        public async Task<IActionResult> Register(string adSoyad, string email, string sifre, string personelNo)
        {
            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(sifre) || string.IsNullOrEmpty(adSoyad))
            {
                ViewBag.Hata = "Lütfen tüm alanları eksiksiz doldurunuz.";
                return View();
            }

            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                AdSoyad = adSoyad,
                PersonelNo = personelNo ?? "1001"
            };

            // Kullanıcıyı veritabanına kaydediyoruz (Identity şifreyi otomatik hash'ler)
            var result = await _userManager.CreateAsync(user, sifre);

            if (result.Succeeded)
            {
                // Kayıt olan kullanıcıyı varsayılan olarak "OgretimUyesi" rolüne atayalım
                await _userManager.AddToRoleAsync(user, "OgretimUyesi");

                // Başarılı kayıt sonrası direkt giriş yapıp panele yönlendirelim
                await _signInManager.SignInAsync(user, isPersistent: false);
                return RedirectToAction("Index", "Dersler");
            }

            // Hata durumunda (Örn: Şifre zayıf veya e-posta zaten kayıtlı)
            ViewBag.Hata = string.Join(", ", result.Errors.Select(e => e.Description));
            return View();
        }
    }
}