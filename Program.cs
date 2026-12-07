using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;
using SinavBasariAnalizSistemi.Services;

namespace SinavBasariAnalizSistemi
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.Services.AddControllersWithViews(options =>
            {
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                var politika = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
                options.Filters.Add(new AuthorizeFilter(politika));
            });
            builder.Services.AddMemoryCache();
            builder.Services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

            builder.Services.AddHttpClient<IYapayZekaEslesmeServisi, YapayZekaEslesmeServisi>();
            builder.Services.AddScoped<SinavAnalizRaporServisi>();
            builder.Services.AddScoped<DonemSonuDegerlendirmeServisi>();
            builder.Services.AddScoped<OgrenciKarneServisi>();
            builder.Services.AddScoped<DonemSonuKarneServisi>();
            builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
                .AddEntityFrameworkStores<AppDbContext>()
                .AddDefaultTokenProviders();
            builder.Services.AddControllersWithViews(options =>
            {
                options.Filters.Add<SinavBasariAnalizSistemi.Services.PasifDonemAdimKilidiFilter>();
            });
            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.LoginPath = "/Account/Login";
                options.AccessDeniedPath = "/Account/AccessDenied";
            });

            var app = builder.Build();

            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseStaticFiles();
            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Account}/{action=Login}/{id?}");

            using (var scope = app.Services.CreateScope())
            {
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

                // 1. Yönergedeki 4 Temel Rol (+ eski ekranlar bozulmasýn diye Admin)
                string[] roller = { "Dekanlik", "BolumBaskani", "OgretimUyesi", "YardimciOgretimElemani", "Admin" };
                foreach (var rol in roller)
                {
                    if (!await roleManager.RoleExistsAsync(rol))
                        await roleManager.CreateAsync(new IdentityRole(rol));
                }

                // 2. Fakülte ve Bölüm Baþlangýç Verisi
                var fakulte = await context.Fakulteler.FirstOrDefaultAsync(f => f.Kod == "TF");
                if (fakulte == null)
                {
                    fakulte = new Fakulte { Ad = "Teknoloji Fakültesi", Kod = "TF", AktifMi = true };
                    context.Fakulteler.Add(fakulte);
                    await context.SaveChangesAsync();
                }

                var bolum = await context.Bolumler.FirstOrDefaultAsync(b => b.Kod == "BM");
                if (bolum == null)
                {
                    bolum = new Bolum { Ad = "Bilgisayar Mühendisliði", Kod = "BM", FakulteId = fakulte.Id, AktifMi = true };
                    context.Bolumler.Add(bolum);
                    await context.SaveChangesAsync();
                }

                // 3. Aktif Akademik Dönem
                if (!await context.AkademikDonemler.AnyAsync())
                {
                    context.AkademikDonemler.Add(new AkademikDonem
                    {
                        AkademikYil = "2026-2027",
                        Donem = Donem.Guz,
                        AktifMi = true,
                        ArsivlendiMi = false
                    });
                    await context.SaveChangesAsync();
                }

                // 4. Varsayýlan Optik Form Þablonu (ornek_optik_cikti.txt formatýna birebir uyumlu)
                if (!await context.OptikFormAyarlari.AnyAsync())
                {
                    context.OptikFormAyarlari.Add(new OptikFormAyari
                    {
                        Ad = "Standart Optik Þablon v1",
                        OgrenciNoBaslangic = 0,
                        OgrenciNoUzunluk = 9,
                        SinavTuruBaslangic = 18,
                        SinavTuruUzunluk = 1,
                        KitapcikBaslangic = 20,
                        KitapcikUzunluk = 1,
                        AdSoyadBaslangic = 21,
                        AdSoyadUzunluk = 21,
                        CevapBaslangic = 42,
                        Kodlama = "UTF-8",
                        Versiyon = 1,
                        AktifMi = true,
                        YururlukTarihi = DateTime.Now
                    });
                    await context.SaveChangesAsync();
                }

                // 5. Varsayýlan Notlandýrma Kuralý ve Harf Notu Aralýklarý
                if (!await context.NotlandirmaKurallari.AnyAsync())
                {
                    var kural = new NotlandirmaKurali
                    {
                        Ad = "Standart Lisans Yönetmeliði v1",
                        VizeAgirlik = 40,
                        FinalAgirlik = 60,
                        ButunlemeFinaleYerGecer = true,
                        Versiyon = 1,
                        AktifMi = true,
                        YururlukTarihi = DateTime.Now,
                        Araliklari = new List<HarfNotuAraligi>
                        {
                            new() { HarfNotu = "AA", AltSinir = 90, UstSinir = 100 },
                            new() { HarfNotu = "BA", AltSinir = 85, UstSinir = 89.99m },
                            new() { HarfNotu = "BB", AltSinir = 80, UstSinir = 84.99m },
                            new() { HarfNotu = "CB", AltSinir = 75, UstSinir = 79.99m },
                            new() { HarfNotu = "CC", AltSinir = 70, UstSinir = 74.99m },
                            new() { HarfNotu = "DC", AltSinir = 60, UstSinir = 69.99m },
                            new() { HarfNotu = "DD", AltSinir = 50, UstSinir = 59.99m },
                            new() { HarfNotu = "FF", AltSinir = 0,  UstSinir = 49.99m }
                        }
                    };
                    context.NotlandirmaKurallari.Add(kural);
                    await context.SaveChangesAsync();
                }

                // 6. Test Ýçin 4 Rol Hesabý (Tahmin edilemeyen þifreler)
                await KullaniciOlusturVeyaGuncelle(userManager, "dekanlik@selcuk.edu.tr", "Dk#9482!Slck", "Teknoloji Dekanlýðý", "1001", "Dekanlik", null);
                await KullaniciOlusturVeyaGuncelle(userManager, "bolumbaskani@selcuk.edu.tr", "Bb#7391!Slck", "Bilgisayar Bölüm Baþkaný", "1002", "BolumBaskani", bolum.Id);
                await KullaniciOlusturVeyaGuncelle(userManager, "helin.ucar@selcuk.edu.tr", "Oe#6284!Slck", "Helin Uçar", "2026", "OgretimUyesi", bolum.Id);
                await KullaniciOlusturVeyaGuncelle(userManager, "yardimci@selcuk.edu.tr", "Yd#5173!Slck", "Arþ. Gör. Yardýmcý", "1003", "YardimciOgretimElemani", bolum.Id);
            }

            app.Run();
        }

        private static async Task KullaniciOlusturVeyaGuncelle(
            UserManager<ApplicationUser> userManager,
            string email, string sifre, string adSoyad, string personelNo, string rol, int? bolumId)
        {
            var kullanici = await userManager.FindByEmailAsync(email);
            if (kullanici == null)
            {
                kullanici = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    AdSoyad = adSoyad,
                    PersonelNo = personelNo,
                    BolumId = bolumId
                };
                var sonuc = await userManager.CreateAsync(kullanici, sifre);
                if (sonuc.Succeeded)
                    await userManager.AddToRoleAsync(kullanici, rol);
            }
            else
            {
                if (kullanici.BolumId == null && bolumId != null)
                {
                    kullanici.BolumId = bolumId;
                    await userManager.UpdateAsync(kullanici);
                }
                if (!await userManager.IsInRoleAsync(kullanici, rol))
                    await userManager.AddToRoleAsync(kullanici, rol);
            }
        }
    }
}