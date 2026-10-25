using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }
        public DbSet<Ogrenci> Ogrenciler { get; set; } = null!;
        public DbSet<Ders> Dersler { get; set; } = null!;  
        public DbSet<Sinav> Sinavlar { get; set; } = null!;
        public DbSet<Soru> Sorular { get; set; } = null!;
        public DbSet<OgrenciSinav> OgrenciSinavlar { get; set; } = null!;
        public DbSet<OgrenciCevap> OgrenciCevaplar { get; set; } = null!;
        public DbSet<CevapAnahtari> CevapAnahtarlari { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Ogrenci>()
                .HasIndex(o => o.OgrenciNo).IsUnique();
            modelBuilder.Entity<Soru>()
                .HasIndex(s => new { s.SinavId, s.SoruNo }).IsUnique();
            modelBuilder.Entity<CevapAnahtari>()
                .HasIndex(c => new { c.SoruId, c.Kitapcik }).IsUnique();
            modelBuilder.Entity<OgrenciSinav>()
                .HasIndex(os => new { os.SinavId, os.OgrenciId }).IsUnique();
            modelBuilder.Entity<OgrenciCevap>()
                .HasIndex(c => new { c.OgrenciSinavId, c.SoruId }).IsUnique();
            modelBuilder.Entity<OgrenciCevap>()
                .HasOne(c => c.Soru)
                .WithMany(s => s.OgrenciCevaplari)
                .HasForeignKey(c => c.SoruId)
                .OnDelete(DeleteBehavior.Restrict);





        }
    }
}

