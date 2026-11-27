using Microsoft.EntityFrameworkCore;

namespace SinavBasariAnalizSistemi.Models
{
    public class OgrenmeCiktisi
    {
        public int Id { get; set; }
        public int DersId { get; set; }
        public string Kod { get; set; } = string.Empty;
        public string Aciklama { get; set; } = string.Empty;
        [Precision(5, 2)]
        public decimal BasariEsigi { get; set; } = 50;
        public int Versiyon { get; set; } = 1;
        public bool AktifMi { get; set; } = true;

        public Ders Ders { get; set; } = null!;
        public List<SoruOgrenmeCiktisi> Eslesmeler { get; set; } = new();
    }
}