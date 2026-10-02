using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeasonalSuccessEdgeOverride : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SeasonalQuestEdgeOverrides_Outcome",
                table: "SeasonalQuestEdgeOverrides");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SeasonalQuestEdgeOverrides_Outcome",
                table: "SeasonalQuestEdgeOverrides",
                sql: "\"Outcome\" IN ('Normal', 'Choice', 'Success', 'Failure')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SeasonalQuestEdgeOverrides_Outcome",
                table: "SeasonalQuestEdgeOverrides");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SeasonalQuestEdgeOverrides_Outcome",
                table: "SeasonalQuestEdgeOverrides",
                sql: "\"Outcome\" IN ('Normal', 'Choice', 'Failure')");
        }
    }
}
