namespace SinavBasariAnalizSistemi.Models
{
    public class OgrenmeCiktisi
    {
        public int Id { get; set; }
        public int DersId { get; set; }
        public string Kod { get; set; } = string.Empty;
        public string Aciklama { get; set; } = string.Empty;
        public Ders Ders { get; set; } = null!;
        public List<SoruOgrenmeCiktisi> Eslesmeler { get; set; } = new();
    }
}
