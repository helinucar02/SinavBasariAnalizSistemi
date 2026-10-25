using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class CevapAnahtari
    {
        public int Id { get; set; }
        [MaxLength(1)]
        public string Kitapcik { get; set; }=string.Empty;
        [MaxLength(25)]
        public string DogruSiklar { get; set; }=string.Empty ;
        public int SoruId { get; set; }
        public Soru Soru { get; set; } = null!;

    }
}
