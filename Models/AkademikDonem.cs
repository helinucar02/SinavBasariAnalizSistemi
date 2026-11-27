using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class AkademikDonem
    {
        public int Id { get; set; }
        [Required, MaxLength(20)]
        public string AkademikYil { get; set; } = string.Empty;
        public Donem Donem { get; set; }
        public bool AktifMi { get; set; } = true;
        public bool ArsivlendiMi { get; set; } = false;
        public DateTime OlusturmaTarihi { get; set; } = DateTime.Now;
    }
}