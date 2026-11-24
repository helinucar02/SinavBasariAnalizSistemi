using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.EntityFrameworkCore;
using SinavBasariAnalizSistemi.Data;
using SinavBasariAnalizSistemi.Models;

namespace SinavBasariAnalizSistemi
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Bütün sayfalar giriþ ister (AccountController'da [AllowAnonymous] olmalý)
            builder.Services.AddControllersWithViews(options =>
            {
                options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
                var politika = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
                options.Filters.Add(new AuthorizeFilter(politika));
            });

            builder.Services.AddDbContext<AppDbContext>(options =>
                options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

            builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
                .AddEntityFrameworkStores<AppDbContext>()
                .AddDefaultTokenProviders();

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

            app.UseAuthentication();   // "Kimsin?"
            app.UseAuthorization();    // "Girebilir misin?"

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Account}/{action=Login}/{id?}");

            // Baþlangýç verisi: roller ve ilk yönetici/öðretim üyesi hesaplarý
            using (var scope = app.Services.CreateScope())
            {
                var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

                foreach (var rol in new[] { "Admin", "OgretimUyesi" })
                {
                    if (!await roleManager.RoleExistsAsync(rol))
                        await roleManager.CreateAsync(new IdentityRole(rol));
                }

                // 1. Admin Hesabý
                if (await userManager.FindByNameAsync("admin") == null)
                {
                    var admin = new ApplicationUser
                    {
                        UserName = "admin@selcuk.edu.tr",
                        Email = "admin@selcuk.edu.tr",
                        AdSoyad = "Sistem Yöneticisi",
                        PersonelNo = "0001"
                    };
                    var sonuc = await userManager.CreateAsync(admin, "Admin123!");
                    if (sonuc.Succeeded)
                        await userManager.AddToRoleAsync(admin, "Admin");
                }

                // 2. Öðretim Üyesi / Helin Uçar Hesabý (Slayt uyumlu)
                if (await userManager.FindByEmailAsync("helin.ucar@selcuk.edu.tr") == null)
                {
                    var ogretmen = new ApplicationUser
                    {
                        UserName = "helin.ucar@selcuk.edu.tr",
                        Email = "helin.ucar@selcuk.edu.tr",
                        AdSoyad = "Helin Uçar",
                        PersonelNo = "2026"
                    };
                    var sonuc = await userManager.CreateAsync(ogretmen, "Suteknoloji2026!");
                    if (sonuc.Succeeded)
                        await userManager.AddToRoleAsync(ogretmen, "OgretimUyesi");
                }
            }

            app.Run();
        }
    }
}