using Microsoft.EntityFrameworkCore;

namespace SinavBasariAnalizSistemi.Models
{
    public class NotlandirmaKurali
    {
        public int Id { get; set; }
        public string Ad { get; set; } = string.Empty;
        [Precision(5, 2)]
        public decimal VizeAgirlik { get; set; }
        [Precision(5, 2)]
        public decimal FinalAgirlik { get; set; }
        public bool ButunlemeFinaleYerGecer { get; set; }
        public List<HarfNotuAraligi> Araliklari { get; set; } = new();
    }
}
