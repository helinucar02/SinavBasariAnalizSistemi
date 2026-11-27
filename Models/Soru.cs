using Microsoft.EntityFrameworkCore;

namespace SinavBasariAnalizSistemi.Models
{
    public class Soru
    {
        public int Id { get; set; }
        public int SoruNo { get; set; }
        [Precision(5, 2)]
        public decimal Puan { get; set; }
        public string? Metin { get; set; }
        public string? SeceneklerJson { get; set; }
        public SinavSekli SoruTipi { get; set; } = SinavSekli.CoktanSecmeli;
        public bool IptalEdildiMi { get; set; } = false;
        public bool CokluDogruSik { get; set; } = false;
        public string? AyristirmaUyarisi { get; set; }

        public int SinavId { get; set; }
        public Sinav Sinav { get; set; } = null!;
        public List<CevapAnahtari> CevapAnahtarlari { get; set; } = new();
        public List<OgrenciCevap> OgrenciCevaplari { get; set; } = new();
    }
}