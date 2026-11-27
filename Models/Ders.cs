using Microsoft.EntityFrameworkCore;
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
        public Donem Donem { get; set; }
        public int Yariyil { get; set; } = 1;
        [Precision(4, 1)]
        public decimal Kredi { get; set; } = 3;
        public int Akts { get; set; } = 5;

        public int? BolumId { get; set; }
        public Bolum? Bolum { get; set; }
        public int? AkademikDonemId { get; set; }
        public AkademikDonem? AkademikDonem { get; set; }
        public int? NotlandirmaKuraliId { get; set; }
        public NotlandirmaKurali? NotlandirmaKurali { get; set; }
        public List<Sinav> Sinavlar { get; set; } = new();
        public List<OgrenmeCiktisi> OgrenmeCiktilari { get; set; } = new();


    }
}
