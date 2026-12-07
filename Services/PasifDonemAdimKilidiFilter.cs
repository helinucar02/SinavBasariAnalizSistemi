using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Services
{
    public class PasifDonemAdimKilidiFilter : IAsyncActionFilter
    {
        private readonly AppDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ITempDataDictionaryFactory _tempDataFactory;

        private static readonly HashSet<string> KilitliAdimlar = new(StringComparer.OrdinalIgnoreCase)
        {
            "DosyaYukle",
            "CevapAnahtari",
            "VeriEslestirme",
            "NotDuzenleme",
            "OgrenmeCiktilari",
            "SoruTanimla",
            "Puanlama"
        };

        public PasifDonemAdimKilidiFilter(
            AppDbContext context,
            UserManager<ApplicationUser> userManager,
            ITempDataDictionaryFactory tempDataFactory)
        {
            _context = context;
            _userManager = userManager;
            _tempDataFactory = tempDataFactory;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            string controller = context.RouteData.Values["controller"]?.ToString() ?? "";
            string action = context.RouteData.Values["action"]?.ToString() ?? "";

            if ((controller == "Optik" || controller == "AcikUcluSinav") && KilitliAdimlar.Contains(action))
            {
                int? dersId = null;
                if (context.ActionArguments.TryGetValue("id", out var idObj) && idObj is int idVal)
                    dersId = idVal;
                else if (context.ActionArguments.TryGetValue("dersId", out var dIdObj) && dIdObj is int dIdVal)
                    dersId = dIdVal;

                int? sinavId = context.ActionArguments.TryGetValue("sinavId", out var sIdObj) && sIdObj is int sIdVal
                    ? sIdVal
                    : null;

                if (dersId.HasValue)
                {
                    bool yetkili = await IslemYetkiliMiAsync(context.HttpContext, dersId.Value);
                    if (!yetkili)
                    {
                        if (HttpMethods.IsPost(context.HttpContext.Request.Method))
                        {
                            context.Result = new ForbidResult();
                            return;
                        }

                        var tempData = _tempDataFactory.GetTempData(context.HttpContext);
                        tempData["Hata"] = "Pasif veya arşivlenmiş dönem derslerinde yalnızca Analiz & Rapor görüntülenebilir.";
                        context.Result = new RedirectToActionResult("AnalizRapor", "Optik", new { id = dersId.Value, sinavId });
                        return;
                    }
                }
            }

            await next();
        }

        private async Task<bool> IslemYetkiliMiAsync(HttpContext httpContext, int dersId)
        {
            var user = await _userManager.GetUserAsync(httpContext.User);
            if (user == null) return false;

            var ders = await _context.Dersler
                .Include(d => d.AkademikDonem)
                .FirstOrDefaultAsync(d => d.Id == dersId);

            if (ders == null) return false;
            if (ders.AkademikDonem != null && ders.AkademikDonem.ArsivlendiMi)
                return false;

            var aktifDonem = await _context.AkademikDonemler
                .FirstOrDefaultAsync(ad => ad.AktifMi && !ad.ArsivlendiMi);

            if (aktifDonem != null && (ders.AkademikYil != aktifDonem.AkademikYil || ders.Donem != aktifDonem.Donem))
                return false;

            return await _context.DersEgitmenler.AnyAsync(de => de.DersId == dersId && de.KullaniciId == user.Id);
        }
    }
}