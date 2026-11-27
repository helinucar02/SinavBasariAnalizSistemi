using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class SupheliOptikKaydi
    {
        public int Id { get; set; }
        public int SinavId { get; set; }
        [MaxLength(30)]
        public string OkunanOgrenciNo { get; set; } = string.Empty;
        [MaxLength(150)]
        public string OkunanAdSoyad { get; set; } = string.Empty;
        [MaxLength(5)]
        public string Kitapcik { get; set; } = "A";
        [MaxLength(100)]
        public string CevapDizisi { get; set; } = string.Empty;
        [MaxLength(250)]
        public string SorunAciklamasi { get; set; } = string.Empty;
        public bool CozulduMu { get; set; } = false;
        public int? EslesenOgrenciId { get; set; }

        public Sinav Sinav { get; set; } = null!;
        public Ogrenci? EslesenOgrenci { get; set; }
    }
}