using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SepetMarket.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyIsTrial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsTrial",
                table: "Companies",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsTrial",
                table: "Companies");
        }
    }
}
