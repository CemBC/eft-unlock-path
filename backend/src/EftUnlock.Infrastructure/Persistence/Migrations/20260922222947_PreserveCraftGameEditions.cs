using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PreserveCraftGameEditions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "GameEditions",
                table: "Crafts",
                type: "text[]",
                nullable: false,
                defaultValue: new string[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GameEditions",
                table: "Crafts");
        }
    }
}
