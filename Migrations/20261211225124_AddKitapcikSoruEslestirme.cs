using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SinavBasariAnalizSistemi.Migrations
{
    /// <inheritdoc />
    public partial class AddKitapcikSoruEslestirme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "KitapcikSoruEslestirmeleri",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SinavId = table.Column<int>(type: "int", nullable: false),
                    KitapcikHarfi = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    AKarsilikSoruNo = table.Column<int>(type: "int", nullable: false),
                    KitapcikSoruNo = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_KitapcikSoruEslestirmeleri", x => x.Id);
                    table.ForeignKey(
                        name: "FK_KitapcikSoruEslestirmeleri_Sinavlar_SinavId",
                        column: x => x.SinavId,
                        principalTable: "Sinavlar",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_KitapcikSoruEslestirmeleri_SinavId",
                table: "KitapcikSoruEslestirmeleri",
                column: "SinavId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "KitapcikSoruEslestirmeleri");
        }
    }
}
