using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class Ders
    {
        public int Id { get; set; }
        [Required]
        [MaxLength(200)]
        public string DersAdi { get; set; }=string.Empty;
        [Required]
        [MaxLength(20)]
        public string DersKodu { get; set; } =string.Empty;
        [Required]
        [MaxLength(20)]
        public string AkademikYil { get; set; }= string.Empty;
        public List<Sinav> Sinavlar { get; set; } = new();
        public Donem Donem { get; set; }

    }
}
