using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MultiGameModeSnapshotLookup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_SourceSnapshots_GameMode_Endpoint_Id",
                table: "SourceSnapshots",
                columns: new[] { "GameMode", "Endpoint", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SourceSnapshots_GameMode_Endpoint_Id",
                table: "SourceSnapshots");
        }
    }
}
