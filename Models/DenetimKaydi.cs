using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class DenetimKaydi
    {
        public int Id { get; set; }
        public string? KullaniciId { get; set; }
        [MaxLength(100)]
        public string IslemTuru { get; set; } = string.Empty;
        [MaxLength(500)]
        public string Aciklama { get; set; } = string.Empty;
        public DateTime Tarih { get; set; } = DateTime.Now;

        public ApplicationUser? Kullanici { get; set; }
    }
}