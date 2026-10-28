namespace SinavBasariAnalizSistemi.Models
{
    public class SifreSifirlamaTalebi
    {
        public int Id { get; set; }
        public string KullaniciId { get; set; } = string.Empty;
        public TalepDurumu Durum { get; set; }
        public DateTime TalepTarihi { get; set; }
        public DateTime? IslemTarihi { get; set; }
        public ApplicationUser Kullanici { get; set; } = null!;
    }
}
