using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi.Data
{
    public class AppDbContext : IdentityDbContext<ApplicationUser>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Fakulte> Fakulteler { get; set; } = null!;
        public DbSet<Bolum> Bolumler { get; set; } = null!;
        public DbSet<AkademikDonem> AkademikDonemler { get; set; } = null!;
        public DbSet<Ogrenci> Ogrenciler { get; set; } = null!;
        public DbSet<Ders> Dersler { get; set; } = null!;
        public DbSet<Sinav> Sinavlar { get; set; } = null!;
        public DbSet<Soru> Sorular { get; set; } = null!;
        public DbSet<OgrenciSinav> OgrenciSinavlar { get; set; } = null!;
        public DbSet<OgrenciCevap> OgrenciCevaplar { get; set; } = null!;
        public DbSet<CevapAnahtari> CevapAnahtarlari { get; set; } = null!;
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
        public DbSet<SupheliOptikKaydi> SupheliOptikKayitlari { get; set; } = null!;
        public DbSet<NotDegisiklikLogu> NotDegisiklikLoglari { get; set; } = null!;
        public DbSet<DenetimKaydi> DenetimKayitlari { get; set; } = null!;
        public DbSet<KitapcikSoruEslestirme> KitapcikSoruEslestirmeleri => Set<KitapcikSoruEslestirme>();
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Ogrenci>().HasIndex(o => o.OgrenciNo).IsUnique();
            modelBuilder.Entity<Ders>().HasIndex(d => new { d.DersKodu, d.AkademikYil, d.Donem }).IsUnique();
            modelBuilder.Entity<Soru>().HasIndex(s => new { s.SinavId, s.SoruNo }).IsUnique();
            modelBuilder.Entity<CevapAnahtari>().HasIndex(c => new { c.SoruId, c.Kitapcik }).IsUnique();
            modelBuilder.Entity<OgrenciSinav>().HasIndex(os => new { os.SinavId, os.OgrenciId }).IsUnique();
            modelBuilder.Entity<OgrenciCevap>().HasIndex(c => new { c.OgrenciSinavId, c.SoruId }).IsUnique();

            modelBuilder.Entity<OgrenciCevap>()
                .HasOne(c => c.Soru)
                .WithMany(s => s.OgrenciCevaplari)
                .HasForeignKey(c => c.SoruId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SoruOgrenmeCiktisi>()
                .HasKey(soc => new { soc.SoruId, soc.OgrenmeCiktisiId });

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

            modelBuilder.Entity<DersOgrenci>()
                .HasKey(x => new { x.DersId, x.OgrenciId });

            modelBuilder.Entity<Bolum>()
                .HasOne(b => b.Fakulte)
                .WithMany(f => f.Bolumler)
                .HasForeignKey(b => b.FakulteId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ApplicationUser>()
                .HasOne(u => u.Bolum)
                .WithMany(b => b.Kullanicilar)
                .HasForeignKey(u => u.BolumId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Ders>()
                .HasOne(d => d.Bolum)
                .WithMany(b => b.Dersler)
                .HasForeignKey(d => d.BolumId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Ders>()
                .HasOne(d => d.AkademikDonem)
                .WithMany()
                .HasForeignKey(d => d.AkademikDonemId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Ders>()
                .HasOne(d => d.NotlandirmaKurali)
                .WithMany()
                .HasForeignKey(d => d.NotlandirmaKuraliId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Sinav>()
                .HasOne(s => s.OptikFormAyari)
                .WithMany()
                .HasForeignKey(s => s.OptikFormAyariId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<SupheliOptikKaydi>()
                .HasOne(sk => sk.EslesenOgrenci)
                .WithMany()
                .HasForeignKey(sk => sk.EslesenOgrenciId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<NotDegisiklikLogu>()
                .HasOne(l => l.DegistirenKullanici)
                .WithMany()
                .HasForeignKey(l => l.DegistirenKullaniciId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<DenetimKaydi>()
                .HasOne(dk => dk.Kullanici)
                .WithMany()
                .HasForeignKey(dk => dk.KullaniciId)
                .OnDelete(DeleteBehavior.Restrict);
        }
    }
}