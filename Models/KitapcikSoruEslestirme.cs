using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SinavBasariAnalizSistemi.Models
{
    public class KitapcikSoruEslestirme
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int SinavId { get; set; }

        [ForeignKey(nameof(SinavId))]
        public Sinav? Sinav { get; set; }

        [Required]
        [StringLength(5)]
        public string KitapcikHarfi { get; set; } = "B";

        [Required]
        public int AKarsilikSoruNo { get; set; }

        [Required]
        public int KitapcikSoruNo { get; set; }
    }
}