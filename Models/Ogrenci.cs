using System.ComponentModel.DataAnnotations;

namespace SinavBasariAnalizSistemi.Models
{
    public class Ogrenci
    {
        public int Id { get; set; }
        [Required(ErrorMessage = "Öğrenci numarası boş bırakılamaz.")]
        [MaxLength(20)]
        public string OgrenciNo { get; set; }=string.Empty;
        [Required(ErrorMessage = "Ad soyad boş bırakılamaz.")]
        [MaxLength(150)]
        public string AdSoyad { get; set; }= string.Empty;
        public List<OgrenciSinav> OgrenciSinavlar { get; set; } = new();
        public OgretimTuru OgretimTuru { get; set; }
    }
}
