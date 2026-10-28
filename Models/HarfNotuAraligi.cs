using Microsoft.EntityFrameworkCore;

namespace SinavBasariAnalizSistemi.Models
{
    public class HarfNotuAraligi
    {
        public int Id { get; set; }
        public int NotlandirmaKuraliId { get; set; }
        public string HarfNotu { get; set; } = string.Empty;
        [Precision(5, 2)]
        public decimal AltSinir { get; set; }
        [Precision(5, 2)]
        public decimal UstSinir { get; set; }
        public NotlandirmaKurali NotlandirmaKurali { get; set; } = null!;
    }
}
