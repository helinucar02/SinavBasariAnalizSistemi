using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class NotDegisiklikLogu
    {
        public int Id { get; set; }
        public int OgrenciSinavId { get; set; }
        [Precision(5, 2)]
        public decimal EskiPuan { get; set; }
        [Precision(5, 2)]
        public decimal YeniPuan { get; set; }
        [Required, MaxLength(500)]
        public string Gerekce { get; set; } = string.Empty;
        public string DegistirenKullaniciId { get; set; } = string.Empty;
        public DateTime DegisiklikTarihi { get; set; } = DateTime.Now;

        public OgrenciSinav OgrenciSinav { get; set; } = null!;
        public ApplicationUser DegistirenKullanici { get; set; } = null!;
    }
}