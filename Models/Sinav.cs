using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class Sinav
    {
        public int Id { get; set; }
        [MaxLength(150)]
        public string? Baslik { get; set; }
        public DateTime Tarih { get; set; }
        [Precision(5, 2)]
        public decimal ToplamPuan { get; set; } = 100;
        [Precision(5, 2)]
        public decimal AgirlikYuzdesi { get; set; } = 40;
        public int KitapcikSayisi { get; set; } = 1;
        [Range(1, 100)]
        public int SoruSayisi { get; set; } = 25;
        public SinavTuru Tur { get; set; }
        public SinavSekli Sekil { get; set; }

        public bool CevapAnahtariOnaylandi { get; set; } = false;
        public bool CiktiEslesmesiOnaylandi { get; set; } = false;
        public int? OptikFormAyariId { get; set; }
        public OptikFormAyari? OptikFormAyari { get; set; }

        public int DersId { get; set; }
        public Ders Ders { get; set; } = null!;
        public List<Soru> Sorular { get; set; } = new();
        public List<OgrenciSinav> OgrenciSinavlari { get; set; } = new();
        public List<SupheliOptikKaydi> SupheliOptikKayitlari { get; set; } = new();
    }
}