using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Services;

namespace SinavBasariAnalizSistemi.Controllers
{
    public partial class OptikController
    {
        [HttpGet]
        public async Task<IActionResult> OgrenciKarneJson(
            int id,
            int ogrenciSinavId,
            [FromServices] OgrenciKarneServisi karneServisi,
            CancellationToken ct = default)
        {
            if (!await DerseIslemYetkiliMiAsync(id)) return Forbid();

            var karne = await karneServisi.KarneGetirAsync(ogrenciSinavId, ct);
            if (karne == null) return NotFound();

            return Json(karne);
        }
    }
}