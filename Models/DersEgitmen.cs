namespace SinavBasariAnalizSistemi.Models
{
    public class DersEgitmen
    {
        public int DersId { get; set; }
        public string KullaniciId { get; set; } = string.Empty;
        public bool YardimciMi { get; set; } = false;
        public DateTime AtamaTarihi { get; set; } = DateTime.Now;

        public Ders Ders { get; set; } = null!;
        public ApplicationUser Kullanici { get; set; } = null!;
    }
}