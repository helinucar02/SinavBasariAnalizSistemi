using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class OgrenciCevap
    {
        public int Id { get; set; }
        [MaxLength(5)]
        public string? VerilenSik {  get; set; }
        public bool? DogruMu { get; set; }
        [Precision(5, 2)]
        public decimal AlinanPuan { get; set; }
        public int OgrenciSinavId { get; set; }
        public OgrenciSinav OgrenciSinav { get; set; } = null!;
        public int SoruId { get; set; }
        public Soru Soru { get; set; } = null!;
    }
}
