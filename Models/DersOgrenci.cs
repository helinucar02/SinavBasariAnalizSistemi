namespace SinavBasariAnalizSistemi.Models
{
    public class DersOgrenci
    {
        public int DersId { get; set; }
        public int OgrenciId { get; set; }

        public Ders Ders { get; set; } = null!;
        public Ogrenci Ogrenci { get; set; } = null!;
    }
}