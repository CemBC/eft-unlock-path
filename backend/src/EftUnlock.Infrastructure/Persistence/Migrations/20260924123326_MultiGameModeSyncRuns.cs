using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MultiGameModeSyncRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GameMode",
                table: "SyncRuns",
                type: "varchar",
                nullable: false,
                defaultValue: "regular");

            migrationBuilder.CreateIndex(
                name: "IX_SyncRuns_GameMode_Status_Id",
                table: "SyncRuns",
                columns: new[] { "GameMode", "Status", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SyncRuns_GameMode_Status_Id",
                table: "SyncRuns");

            migrationBuilder.DropColumn(
                name: "GameMode",
                table: "SyncRuns");
        }
    }
}
