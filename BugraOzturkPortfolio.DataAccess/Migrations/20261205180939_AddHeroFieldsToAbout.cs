using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BugraOzturkPortfolio.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddHeroFieldsToAbout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FullName",
                table: "Abouts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeroBadgeText",
                table: "Abouts",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeroExperienceSummary",
                table: "Abouts",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeroShortDescription",
                table: "Abouts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeroTechSummary",
                table: "Abouts",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FullName",
                table: "Abouts");

            migrationBuilder.DropColumn(
                name: "HeroBadgeText",
                table: "Abouts");

            migrationBuilder.DropColumn(
                name: "HeroExperienceSummary",
                table: "Abouts");

            migrationBuilder.DropColumn(
                name: "HeroShortDescription",
                table: "Abouts");

            migrationBuilder.DropColumn(
                name: "HeroTechSummary",
                table: "Abouts");
        }
    }
}
