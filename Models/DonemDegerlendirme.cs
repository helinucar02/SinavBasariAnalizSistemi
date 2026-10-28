using Microsoft.EntityFrameworkCore;

namespace SinavBasariAnalizSistemi.Models
{
    public class DonemDegerlendirme
    {
        public int Id { get; set; }
        public int DersId { get; set; }
        public int OgrenciId { get; set; }
        public int NotlandirmaKuraliId { get; set; }
        [Precision(5, 2)]
        public decimal VizePuan { get; set; }
        [Precision(5, 2)]
        public decimal FinalPuan { get; set; }
        [Precision(5, 2)]
        public decimal DonemSonuPuan { get; set; }
        public string? HarfNotu { get; set; }

        public Ders Ders { get; set; } = null!;
        public Ogrenci Ogrenci { get; set; } = null!;
        public NotlandirmaKurali NotlandirmaKurali { get; set; } = null!;
    }
}
