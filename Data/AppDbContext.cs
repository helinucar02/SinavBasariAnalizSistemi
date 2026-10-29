using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace SinavBasariAnalizSistemi.Data
{
    public class AppDbContext : IdentityDbContext<ApplicationUser>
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

        // Yeni Eklenen DbSet'ler
        public DbSet<OgrenmeCiktisi> OgrenmeCiktilari { get; set; } = null!;
        public DbSet<SoruOgrenmeCiktisi> SoruOgrenmeCiktilari { get; set; } = null!;
        public DbSet<NotlandirmaKurali> NotlandirmaKurallari { get; set; } = null!;
        public DbSet<HarfNotuAraligi> HarfNotuAraliklari { get; set; } = null!;
        public DbSet<OptikFormAyari> OptikFormAyarlari { get; set; } = null!;
        public DbSet<DonemDegerlendirme> DonemDegerlendirmeler { get; set; } = null!;
        public DbSet<DersEgitmen> DersEgitmenler { get; set; } = null!;
        public DbSet<SifreSifirlamaTalebi> SifreSifirlamaTalepleri { get; set; } = null!;
        public DbSet<AiAnaliz> AiAnalizler { get; set; } = null!;
        public DbSet<DersOgrenci> DersOgrenciler { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<Ogrenci>().HasIndex(o => o.OgrenciNo).IsUnique();
            modelBuilder.Entity<Soru>().HasIndex(s => new { s.SinavId, s.SoruNo }).IsUnique();
            modelBuilder.Entity<CevapAnahtari>().HasIndex(c => new { c.SoruId, c.Kitapcik }).IsUnique();
            modelBuilder.Entity<OgrenciSinav>().HasIndex(os => new { os.SinavId, os.OgrenciId }).IsUnique();
            modelBuilder.Entity<OgrenciCevap>().HasIndex(c => new { c.OgrenciSinavId, c.SoruId }).IsUnique();

            modelBuilder.Entity<OgrenciCevap>()
                .HasOne(c => c.Soru)
                .WithMany(s => s.OgrenciCevaplari)
                .HasForeignKey(c => c.SoruId)
                .OnDelete(DeleteBehavior.Restrict);

            // Çoklu Anahtarlar (Composite Keys)
            modelBuilder.Entity<SoruOgrenmeCiktisi>()
                .HasKey(soc => new { soc.SoruId, soc.OgrenmeCiktisiId });

            // SQL Server Cascade (Çoklu Yol) Hatasını Önlemek İçin
            modelBuilder.Entity<SoruOgrenmeCiktisi>()
                .HasOne(soc => soc.Soru)
                .WithMany()
                .HasForeignKey(soc => soc.SoruId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SoruOgrenmeCiktisi>()
                .HasOne(soc => soc.OgrenmeCiktisi)
                .WithMany(o => o.Eslesmeler)
                .HasForeignKey(soc => soc.OgrenmeCiktisiId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<DersEgitmen>()
                .HasKey(de => new { de.DersId, de.KullaniciId });
            modelBuilder.Entity<DersEgitmen>()
                .HasKey(de => new { de.DersId, de.KullaniciId });
            modelBuilder.Entity<DersOgrenci>()
                .HasKey(x => new { x.DersId, x.OgrenciId });

        }
    }
}