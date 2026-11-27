using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SinavBasariAnalizSistemi.Migrations
{
    /// <inheritdoc />
    public partial class YonergeAltyapisi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AiGerekce",
                table: "SoruOgrenmeCiktilari",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "BirincilMi",
                table: "SoruOgrenmeCiktilari",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "KatkiAgirligi",
                table: "SoruOgrenmeCiktilari",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "AyristirmaUyarisi",
                table: "Sorular",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CokluDogruSik",
                table: "Sorular",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IptalEdildiMi",
                table: "Sorular",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SeceneklerJson",
                table: "Sorular",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SoruTipi",
                table: "Sorular",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "AgirlikYuzdesi",
                table: "Sinavlar",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Baslik",
                table: "Sinavlar",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CevapAnahtariOnaylandi",
                table: "Sinavlar",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CiktiEslesmesiOnaylandi",
                table: "Sinavlar",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "OptikFormAyariId",
                table: "Sinavlar",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AktifMi",
                table: "OptikFormAyarlari",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Versiyon",
                table: "OptikFormAyarlari",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "YururlukTarihi",
                table: "OptikFormAyarlari",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<bool>(
                name: "AktifMi",
                table: "OgrenmeCiktilari",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "BasariEsigi",
                table: "OgrenmeCiktilari",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "Versiyon",
                table: "OgrenmeCiktilari",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "OgrenciNo",
                table: "Ogrenciler",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(9)",
                oldMaxLength: 9);

            migrationBuilder.AddColumn<bool>(
                name: "AktifMi",
                table: "NotlandirmaKurallari",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Versiyon",
                table: "NotlandirmaKurallari",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "YururlukTarihi",
                table: "NotlandirmaKurallari",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<int>(
                name: "AkademikDonemId",
                table: "Dersler",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Akts",
                table: "Dersler",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "BolumId",
                table: "Dersler",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Kredi",
                table: "Dersler",
                type: "decimal(4,1)",
                precision: 4,
                scale: 1,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "NotlandirmaKuraliId",
                table: "Dersler",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Yariyil",
                table: "Dersler",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "AtamaTarihi",
                table: "DersEgitmenler",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<bool>(
                name: "YardimciMi",
                table: "DersEgitmenler",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "BolumId",
                table: "AspNetUsers",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModelSurumu",
                table: "AiAnalizler",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "OgretimElemaniNotu",
                table: "AiAnalizler",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "OnaylandiMi",
                table: "AiAnalizler",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AkademikDonemler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AkademikYil = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Donem = table.Column<int>(type: "int", nullable: false),
                    AktifMi = table.Column<bool>(type: "bit", nullable: false),
                    ArsivlendiMi = table.Column<bool>(type: "bit", nullable: false),
                    OlusturmaTarihi = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AkademikDonemler", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "DenetimKayitlari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    KullaniciId = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    IslemTuru = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Aciklama = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Tarih = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DenetimKayitlari", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DenetimKayitlari_AspNetUsers_KullaniciId",
                        column: x => x.KullaniciId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Fakulteler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ad = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Kod = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AktifMi = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Fakulteler", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NotDegisiklikLoglari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OgrenciSinavId = table.Column<int>(type: "int", nullable: false),
                    EskiPuan = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    YeniPuan = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Gerekce = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DegistirenKullaniciId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    DegisiklikTarihi = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotDegisiklikLoglari", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotDegisiklikLoglari_AspNetUsers_DegistirenKullaniciId",
                        column: x => x.DegistirenKullaniciId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_NotDegisiklikLoglari_OgrenciSinavlar_OgrenciSinavId",
                        column: x => x.OgrenciSinavId,
                        principalTable: "OgrenciSinavlar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SupheliOptikKayitlari",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SinavId = table.Column<int>(type: "int", nullable: false),
                    OkunanOgrenciNo = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    OkunanAdSoyad = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Kitapcik = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    CevapDizisi = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    SorunAciklamasi = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    CozulduMu = table.Column<bool>(type: "bit", nullable: false),
                    EslesenOgrenciId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupheliOptikKayitlari", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupheliOptikKayitlari_Ogrenciler_EslesenOgrenciId",
                        column: x => x.EslesenOgrenciId,
                        principalTable: "Ogrenciler",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupheliOptikKayitlari_Sinavlar_SinavId",
                        column: x => x.SinavId,
                        principalTable: "Sinavlar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Bolumler",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Ad = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Kod = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AktifMi = table.Column<bool>(type: "bit", nullable: false),
                    FakulteId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Bolumler", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Bolumler_Fakulteler_FakulteId",
                        column: x => x.FakulteId,
                        principalTable: "Fakulteler",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sinavlar_OptikFormAyariId",
                table: "Sinavlar",
                column: "OptikFormAyariId");

            migrationBuilder.CreateIndex(
                name: "IX_Dersler_AkademikDonemId",
                table: "Dersler",
                column: "AkademikDonemId");

            migrationBuilder.CreateIndex(
                name: "IX_Dersler_BolumId",
                table: "Dersler",
                column: "BolumId");

            migrationBuilder.CreateIndex(
                name: "IX_Dersler_DersKodu_AkademikYil_Donem",
                table: "Dersler",
                columns: new[] { "DersKodu", "AkademikYil", "Donem" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Dersler_NotlandirmaKuraliId",
                table: "Dersler",
                column: "NotlandirmaKuraliId");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_BolumId",
                table: "AspNetUsers",
                column: "BolumId");

            migrationBuilder.CreateIndex(
                name: "IX_Bolumler_FakulteId",
                table: "Bolumler",
                column: "FakulteId");

            migrationBuilder.CreateIndex(
                name: "IX_DenetimKayitlari_KullaniciId",
                table: "DenetimKayitlari",
                column: "KullaniciId");

            migrationBuilder.CreateIndex(
                name: "IX_NotDegisiklikLoglari_DegistirenKullaniciId",
                table: "NotDegisiklikLoglari",
                column: "DegistirenKullaniciId");

            migrationBuilder.CreateIndex(
                name: "IX_NotDegisiklikLoglari_OgrenciSinavId",
                table: "NotDegisiklikLoglari",
                column: "OgrenciSinavId");

            migrationBuilder.CreateIndex(
                name: "IX_SupheliOptikKayitlari_EslesenOgrenciId",
                table: "SupheliOptikKayitlari",
                column: "EslesenOgrenciId");

            migrationBuilder.CreateIndex(
                name: "IX_SupheliOptikKayitlari_SinavId",
                table: "SupheliOptikKayitlari",
                column: "SinavId");

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUsers_Bolumler_BolumId",
                table: "AspNetUsers",
                column: "BolumId",
                principalTable: "Bolumler",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Dersler_AkademikDonemler_AkademikDonemId",
                table: "Dersler",
                column: "AkademikDonemId",
                principalTable: "AkademikDonemler",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Dersler_Bolumler_BolumId",
                table: "Dersler",
                column: "BolumId",
                principalTable: "Bolumler",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Dersler_NotlandirmaKurallari_NotlandirmaKuraliId",
                table: "Dersler",
                column: "NotlandirmaKuraliId",
                principalTable: "NotlandirmaKurallari",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Sinavlar_OptikFormAyarlari_OptikFormAyariId",
                table: "Sinavlar",
                column: "OptikFormAyariId",
                principalTable: "OptikFormAyarlari",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUsers_Bolumler_BolumId",
                table: "AspNetUsers");

            migrationBuilder.DropForeignKey(
                name: "FK_Dersler_AkademikDonemler_AkademikDonemId",
                table: "Dersler");

            migrationBuilder.DropForeignKey(
                name: "FK_Dersler_Bolumler_BolumId",
                table: "Dersler");

            migrationBuilder.DropForeignKey(
                name: "FK_Dersler_NotlandirmaKurallari_NotlandirmaKuraliId",
                table: "Dersler");

            migrationBuilder.DropForeignKey(
                name: "FK_Sinavlar_OptikFormAyarlari_OptikFormAyariId",
                table: "Sinavlar");

            migrationBuilder.DropTable(
                name: "AkademikDonemler");

            migrationBuilder.DropTable(
                name: "Bolumler");

            migrationBuilder.DropTable(
                name: "DenetimKayitlari");

            migrationBuilder.DropTable(
                name: "NotDegisiklikLoglari");

            migrationBuilder.DropTable(
                name: "SupheliOptikKayitlari");

            migrationBuilder.DropTable(
                name: "Fakulteler");

            migrationBuilder.DropIndex(
                name: "IX_Sinavlar_OptikFormAyariId",
                table: "Sinavlar");

            migrationBuilder.DropIndex(
                name: "IX_Dersler_AkademikDonemId",
                table: "Dersler");

            migrationBuilder.DropIndex(
                name: "IX_Dersler_BolumId",
                table: "Dersler");

            migrationBuilder.DropIndex(
                name: "IX_Dersler_DersKodu_AkademikYil_Donem",
                table: "Dersler");

            migrationBuilder.DropIndex(
                name: "IX_Dersler_NotlandirmaKuraliId",
                table: "Dersler");

            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_BolumId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "AiGerekce",
                table: "SoruOgrenmeCiktilari");

            migrationBuilder.DropColumn(
                name: "BirincilMi",
                table: "SoruOgrenmeCiktilari");

            migrationBuilder.DropColumn(
                name: "KatkiAgirligi",
                table: "SoruOgrenmeCiktilari");

            migrationBuilder.DropColumn(
                name: "AyristirmaUyarisi",
                table: "Sorular");

            migrationBuilder.DropColumn(
                name: "CokluDogruSik",
                table: "Sorular");

            migrationBuilder.DropColumn(
                name: "IptalEdildiMi",
                table: "Sorular");

            migrationBuilder.DropColumn(
                name: "SeceneklerJson",
                table: "Sorular");

            migrationBuilder.DropColumn(
                name: "SoruTipi",
                table: "Sorular");

            migrationBuilder.DropColumn(
                name: "AgirlikYuzdesi",
                table: "Sinavlar");

            migrationBuilder.DropColumn(
                name: "Baslik",
                table: "Sinavlar");

            migrationBuilder.DropColumn(
                name: "CevapAnahtariOnaylandi",
                table: "Sinavlar");

            migrationBuilder.DropColumn(
                name: "CiktiEslesmesiOnaylandi",
                table: "Sinavlar");

            migrationBuilder.DropColumn(
                name: "OptikFormAyariId",
                table: "Sinavlar");

            migrationBuilder.DropColumn(
                name: "AktifMi",
                table: "OptikFormAyarlari");

            migrationBuilder.DropColumn(
                name: "Versiyon",
                table: "OptikFormAyarlari");

            migrationBuilder.DropColumn(
                name: "YururlukTarihi",
                table: "OptikFormAyarlari");

            migrationBuilder.DropColumn(
                name: "AktifMi",
                table: "OgrenmeCiktilari");

            migrationBuilder.DropColumn(
                name: "BasariEsigi",
                table: "OgrenmeCiktilari");

            migrationBuilder.DropColumn(
                name: "Versiyon",
                table: "OgrenmeCiktilari");

            migrationBuilder.DropColumn(
                name: "AktifMi",
                table: "NotlandirmaKurallari");

            migrationBuilder.DropColumn(
                name: "Versiyon",
                table: "NotlandirmaKurallari");

            migrationBuilder.DropColumn(
                name: "YururlukTarihi",
                table: "NotlandirmaKurallari");

            migrationBuilder.DropColumn(
                name: "AkademikDonemId",
                table: "Dersler");

            migrationBuilder.DropColumn(
                name: "Akts",
                table: "Dersler");

            migrationBuilder.DropColumn(
                name: "BolumId",
                table: "Dersler");

            migrationBuilder.DropColumn(
                name: "Kredi",
                table: "Dersler");

            migrationBuilder.DropColumn(
                name: "NotlandirmaKuraliId",
                table: "Dersler");

            migrationBuilder.DropColumn(
                name: "Yariyil",
                table: "Dersler");

            migrationBuilder.DropColumn(
                name: "AtamaTarihi",
                table: "DersEgitmenler");

            migrationBuilder.DropColumn(
                name: "YardimciMi",
                table: "DersEgitmenler");

            migrationBuilder.DropColumn(
                name: "BolumId",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "ModelSurumu",
                table: "AiAnalizler");

            migrationBuilder.DropColumn(
                name: "OgretimElemaniNotu",
                table: "AiAnalizler");

            migrationBuilder.DropColumn(
                name: "OnaylandiMi",
                table: "AiAnalizler");

            migrationBuilder.AlterColumn<string>(
                name: "OgrenciNo",
                table: "Ogrenciler",
                type: "nvarchar(9)",
                maxLength: 9,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);
        }
    }
}
