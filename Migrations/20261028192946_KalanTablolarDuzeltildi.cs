using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SinavBasariAnalizSistemi.Migrations
{
    /// <inheritdoc />
    public partial class KalanTablolarDuzeltildi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AiAnalizler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SinavId = table.Column<int>(type: "int", nullable: false),
                    AnalizTuru = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Istek = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Cevap = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ModelAdi = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OlusturmaTarihi = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiAnalizler", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AiAnalizler_Sinavlar_SinavId",
                        column: x => x.SinavId,
                        principalTable: "Sinavlar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ApplicationUsers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AdSoyad = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PersonelNo = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SifreDegistirmeli = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApplicationUsers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NotlandirmaKurallari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ad = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    VizeAgirlik = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    FinalAgirlik = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    ButunlemeFinaleYerGecer = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotlandirmaKurallari", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "OgrenmeCiktilari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DersId = table.Column<int>(type: "int", nullable: false),
                    Kod = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Aciklama = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OgrenmeCiktilari", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OgrenmeCiktilari_Dersler_DersId",
                        column: x => x.DersId,
                        principalTable: "Dersler",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OptikFormAyarlari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ad = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OgrenciNoBaslangic = table.Column<int>(type: "int", nullable: false),
                    OgrenciNoUzunluk = table.Column<int>(type: "int", nullable: false),
                    SinavTuruBaslangic = table.Column<int>(type: "int", nullable: false),
                    SinavTuruUzunluk = table.Column<int>(type: "int", nullable: false),
                    AdSoyadBaslangic = table.Column<int>(type: "int", nullable: false),
                    AdSoyadUzunluk = table.Column<int>(type: "int", nullable: false),
                    KitapcikBaslangic = table.Column<int>(type: "int", nullable: false),
                    KitapcikUzunluk = table.Column<int>(type: "int", nullable: false),
                    CevapBaslangic = table.Column<int>(type: "int", nullable: false),
                    Kodlama = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OptikFormAyarlari", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DersEgitmenler",
                columns: table => new
                {
                    DersId = table.Column<int>(type: "int", nullable: false),
                    KullaniciId = table.Column<string>(type: "nvarchar(450)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DersEgitmenler", x => new { x.DersId, x.KullaniciId });
                    table.ForeignKey(
                        name: "FK_DersEgitmenler_ApplicationUsers_KullaniciId",
                        column: x => x.KullaniciId,
                        principalTable: "ApplicationUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DersEgitmenler_Dersler_DersId",
                        column: x => x.DersId,
                        principalTable: "Dersler",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SifreSifirlamaTalepleri",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KullaniciId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Durum = table.Column<int>(type: "int", nullable: false),
                    TalepTarihi = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IslemTarihi = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SifreSifirlamaTalepleri", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SifreSifirlamaTalepleri_ApplicationUsers_KullaniciId",
                        column: x => x.KullaniciId,
                        principalTable: "ApplicationUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DonemDegerlendirmeler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DersId = table.Column<int>(type: "int", nullable: false),
                    OgrenciId = table.Column<int>(type: "int", nullable: false),
                    NotlandirmaKuraliId = table.Column<int>(type: "int", nullable: false),
                    VizePuan = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    FinalPuan = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    DonemSonuPuan = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    HarfNotu = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DonemDegerlendirmeler", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DonemDegerlendirmeler_Dersler_DersId",
                        column: x => x.DersId,
                        principalTable: "Dersler",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DonemDegerlendirmeler_NotlandirmaKurallari_NotlandirmaKuraliId",
                        column: x => x.NotlandirmaKuraliId,
                        principalTable: "NotlandirmaKurallari",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DonemDegerlendirmeler_Ogrenciler_OgrenciId",
                        column: x => x.OgrenciId,
                        principalTable: "Ogrenciler",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HarfNotuAraliklari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NotlandirmaKuraliId = table.Column<int>(type: "int", nullable: false),
                    HarfNotu = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AltSinir = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    UstSinir = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HarfNotuAraliklari", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HarfNotuAraliklari_NotlandirmaKurallari_NotlandirmaKuraliId",
                        column: x => x.NotlandirmaKuraliId,
                        principalTable: "NotlandirmaKurallari",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SoruOgrenmeCiktilari",
                columns: table => new
                {
                    SoruId = table.Column<int>(type: "int", nullable: false),
                    OgrenmeCiktisiId = table.Column<int>(type: "int", nullable: false),
                    EslesmeKaynagi = table.Column<int>(type: "int", nullable: false),
                    Onaylandi = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SoruOgrenmeCiktilari", x => new { x.SoruId, x.OgrenmeCiktisiId });
                    table.ForeignKey(
                        name: "FK_SoruOgrenmeCiktilari_OgrenmeCiktilari_OgrenmeCiktisiId",
                        column: x => x.OgrenmeCiktisiId,
                        principalTable: "OgrenmeCiktilari",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SoruOgrenmeCiktilari_Sorular_SoruId",
                        column: x => x.SoruId,
                        principalTable: "Sorular",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiAnalizler_SinavId",
                table: "AiAnalizler",
                column: "SinavId");

            migrationBuilder.CreateIndex(
                name: "IX_DersEgitmenler_KullaniciId",
                table: "DersEgitmenler",
                column: "KullaniciId");

            migrationBuilder.CreateIndex(
                name: "IX_DonemDegerlendirmeler_DersId",
                table: "DonemDegerlendirmeler",
                column: "DersId");

            migrationBuilder.CreateIndex(
                name: "IX_DonemDegerlendirmeler_NotlandirmaKuraliId",
                table: "DonemDegerlendirmeler",
                column: "NotlandirmaKuraliId");

            migrationBuilder.CreateIndex(
                name: "IX_DonemDegerlendirmeler_OgrenciId",
                table: "DonemDegerlendirmeler",
                column: "OgrenciId");

            migrationBuilder.CreateIndex(
                name: "IX_HarfNotuAraliklari_NotlandirmaKuraliId",
                table: "HarfNotuAraliklari",
                column: "NotlandirmaKuraliId");

            migrationBuilder.CreateIndex(
                name: "IX_OgrenmeCiktilari_DersId",
                table: "OgrenmeCiktilari",
                column: "DersId");

            migrationBuilder.CreateIndex(
                name: "IX_SifreSifirlamaTalepleri_KullaniciId",
                table: "SifreSifirlamaTalepleri",
                column: "KullaniciId");

            migrationBuilder.CreateIndex(
                name: "IX_SoruOgrenmeCiktilari_OgrenmeCiktisiId",
                table: "SoruOgrenmeCiktilari",
                column: "OgrenmeCiktisiId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiAnalizler");

            migrationBuilder.DropTable(
                name: "DersEgitmenler");

            migrationBuilder.DropTable(
                name: "DonemDegerlendirmeler");

            migrationBuilder.DropTable(
                name: "HarfNotuAraliklari");

            migrationBuilder.DropTable(
                name: "OptikFormAyarlari");

            migrationBuilder.DropTable(
                name: "SifreSifirlamaTalepleri");

            migrationBuilder.DropTable(
                name: "SoruOgrenmeCiktilari");

            migrationBuilder.DropTable(
                name: "NotlandirmaKurallari");

            migrationBuilder.DropTable(
                name: "ApplicationUsers");

            migrationBuilder.DropTable(
                name: "OgrenmeCiktilari");
        }
    }
}
