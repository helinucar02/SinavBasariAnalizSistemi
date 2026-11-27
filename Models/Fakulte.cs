using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class Fakulte
    {
        public int Id { get; set; }
        [Required, MaxLength(150)]
        public string Ad { get; set; } = string.Empty;
        [MaxLength(20)]
        public string Kod { get; set; } = string.Empty;
        public bool AktifMi { get; set; } = true;

        public List<Bolum> Bolumler { get; set; } = new();
    }
}