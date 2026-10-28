namespace SinavBasariAnalizSistemi.Models
{
    public class ApplicationUser
    {
        public string Id { get; set; } = Guid.NewGuid().ToString(); // PK string olduğu için
        public string Email { get; set; } = string.Empty;
        public string AdSoyad { get; set; } = string.Empty;
        public string PersonelNo { get; set; } = string.Empty;
        public bool SifreDegistirmeli { get; set; }
        public List<DersEgitmen> Dersleri { get; set; } = new();
        public List<SifreSifirlamaTalebi> Talepleri { get; set; } = new();
    }
}
