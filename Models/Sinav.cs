using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class Sinav
    {
        public int Id { get; set; }
        public DateTime Tarih { get; set; }
        [Precision(5, 2)]
        public decimal ToplamPuan { get; set; }
        public int KitapcikSayisi { get; set; }
        [Range(1, 50)]                        
        public int SoruSayisi { get; set; } = 25;
        public SinavTuru Tur {  get; set; }
        public SinavSekli Sekil { get; set; }
        public int DersId { get; set; }
        public Ders Ders { get; set; } = null!;
        public List<Soru> Sorular { get; set; } = new();
        public List<OgrenciSinav> OgrenciSinavlari { get; set; } = new();

    }
}
