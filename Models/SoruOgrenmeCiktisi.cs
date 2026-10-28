namespace SinavBasariAnalizSistemi.Models
{
    public class SoruOgrenmeCiktisi
    {
        public int SoruId { get; set; }
        public int OgrenmeCiktisiId { get; set; }
        public EslesmeKaynagi EslesmeKaynagi { get; set; }
        public bool Onaylandi { get; set; }

        public Soru Soru { get; set; } = null!;
        public OgrenmeCiktisi OgrenmeCiktisi { get; set; } = null!;
    }
}
