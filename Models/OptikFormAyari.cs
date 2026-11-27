namespace SinavBasariAnalizSistemi.Models
{
    public class OptikFormAyari
    {
        public int Id { get; set; }
        public string Ad { get; set; } = string.Empty;
        public int OgrenciNoBaslangic { get; set; }
        public int OgrenciNoUzunluk { get; set; }
        public int SinavTuruBaslangic { get; set; }
        public int SinavTuruUzunluk { get; set; }
        public int AdSoyadBaslangic { get; set; }
        public int AdSoyadUzunluk { get; set; }
        public int KitapcikBaslangic { get; set; }
        public int KitapcikUzunluk { get; set; }
        public int CevapBaslangic { get; set; }
        public string Kodlama { get; set; } = "UTF-8";
        public int Versiyon { get; set; } = 1;
        public bool AktifMi { get; set; } = true;
        public DateTime YururlukTarihi { get; set; } = DateTime.Now;
    }
}
