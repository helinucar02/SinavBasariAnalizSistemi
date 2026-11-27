using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class Bolum
    {
        public int Id { get; set; }
        [Required, MaxLength(150)]
        public string Ad { get; set; } = string.Empty;
        [MaxLength(20)]
        public string Kod { get; set; } = string.Empty;
        public bool AktifMi { get; set; } = true;

        public int? FakulteId { get; set; }
        public Fakulte? Fakulte { get; set; }

        public List<ApplicationUser> Kullanicilar { get; set; } = new();
        public List<Ders> Dersler { get; set; } = new();
    }
}