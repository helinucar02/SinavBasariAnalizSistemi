using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class OgrenciSinav
    {
        public int Id { get; set; }
        [MaxLength(1)]
        public string? Kitapcik { get; set; }
        [Precision(5,2)]
        public decimal HamPuan { get; set; }
        [Precision(5, 2)]
        public decimal BonusPuan { get; set; } = 0;
        [Precision(5, 2)]
        public decimal? ProjePuan { get; set; }
        [Precision(5, 2)]
        public decimal NihaiPuan { get; set; }
        public int SinavId { get; set; }
        public Sinav Sinav { get; set; } = null!;
        public int OgrenciId { get; set; }
        public Ogrenci Ogrenci { get; set; } = new();
        public List<OgrenciCevap> OgrenciCevaplari { get; set; } = new();
    }

}
