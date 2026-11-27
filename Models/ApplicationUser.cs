using Microsoft.AspNetCore.Identity;

namespace SinavBasariAnalizSistemi.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string AdSoyad { get; set; } = string.Empty;
        public string PersonelNo { get; set; } = string.Empty;
        public bool SifreDegistirmeli { get; set; }
        public int? BolumId { get; set; }
        public Bolum? Bolum { get; set; }
        public List<DersEgitmen> Dersleri { get; set; } = new();
        public List<SifreSifirlamaTalebi> Talepleri { get; set; } = new();
    }
}