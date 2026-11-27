namespace SinavBasariAnalizSistemi.Models
{
    public class AiAnaliz
    {
        public int Id { get; set; }
        public int SinavId { get; set; }
        public string AnalizTuru { get; set; } = string.Empty; // İleride enum yapılabilir
        public string Istek { get; set; } = string.Empty;
        public string Cevap { get; set; } = string.Empty;
        public string ModelAdi { get; set; } = string.Empty;
        public DateTime OlusturmaTarihi { get; set; }
        public string ModelSurumu { get; set; } = string.Empty;
        public bool OnaylandiMi { get; set; } = false;
        public string? OgretimElemaniNotu { get; set; }
        public Sinav Sinav { get; set; } = null!;
    }
}
