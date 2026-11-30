using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SepetMarket.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyReceiptFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReceiptHeader",
                table: "Companies",
                type: "varchar(150)",
                maxLength: 150,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<string>(
                name: "ReceiptSubFooter",
                table: "Companies",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true)
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceiptHeader",
                table: "Companies");

            migrationBuilder.DropColumn(
                name: "ReceiptSubFooter",
                table: "Companies");
        }
    }
}
