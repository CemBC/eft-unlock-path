using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeasonalWikiImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FeatureFlags",
                columns: table => new
                {
                    Name = table.Column<string>(type: "varchar", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeatureFlags", x => x.Name);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalQuestImportRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    QuestlineKey = table.Column<string>(type: "varchar", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SeedUrl = table.Column<string>(type: "varchar", nullable: false),
                    QuestCount = table.Column<int>(type: "integer", nullable: false),
                    EdgeCount = table.Column<int>(type: "integer", nullable: false),
                    WarningCount = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "varchar", nullable: false),
                    SourceType = table.Column<string>(type: "varchar", nullable: false),
                    ContentHash = table.Column<string>(type: "varchar", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalQuestImportRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalWikiPreviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestlineKey = table.Column<string>(type: "varchar", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SeedUrl = table.Column<string>(type: "varchar", nullable: false),
                    ContentHash = table.Column<string>(type: "varchar", nullable: false),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalWikiPreviews", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalQuests",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    QuestlineKey = table.Column<string>(type: "varchar", nullable: false),
                    CanonicalKey = table.Column<string>(type: "varchar", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    Trader = table.Column<string>(type: "text", nullable: true),
                    ObjectivesJson = table.Column<string>(type: "jsonb", nullable: false),
                    RequirementsJson = table.Column<string>(type: "jsonb", nullable: false),
                    RewardsJson = table.Column<string>(type: "jsonb", nullable: false),
                    SourceType = table.Column<string>(type: "varchar", nullable: false),
                    SourceUrl = table.Column<string>(type: "varchar", nullable: false),
                    SourcePageId = table.Column<long>(type: "bigint", nullable: true),
                    ImportedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ImportRunId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalQuests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeasonalQuests_SeasonalQuestImportRuns_ImportRunId",
                        column: x => x.ImportRunId,
                        principalTable: "SeasonalQuestImportRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalQuestEdges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FromQuestId = table.Column<long>(type: "bigint", nullable: false),
                    ToQuestId = table.Column<long>(type: "bigint", nullable: false),
                    Outcome = table.Column<string>(type: "varchar", nullable: false),
                    ImportRunId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalQuestEdges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeasonalQuestEdges_SeasonalQuestImportRuns_ImportRunId",
                        column: x => x.ImportRunId,
                        principalTable: "SeasonalQuestImportRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeasonalQuestEdges_SeasonalQuests_FromQuestId",
                        column: x => x.FromQuestId,
                        principalTable: "SeasonalQuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SeasonalQuestEdges_SeasonalQuests_ToQuestId",
                        column: x => x.ToQuestId,
                        principalTable: "SeasonalQuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "FeatureFlags",
                columns: new[] { "Name", "IsEnabled", "UpdatedAt" },
                values: new object[] { "seasonalQuestline", false, new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestEdges_FromQuestId_ToQuestId_Outcome",
                table: "SeasonalQuestEdges",
                columns: new[] { "FromQuestId", "ToQuestId", "Outcome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestEdges_ImportRunId",
                table: "SeasonalQuestEdges",
                column: "ImportRunId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestEdges_ToQuestId",
                table: "SeasonalQuestEdges",
                column: "ToQuestId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestImportRuns_SourceType_QuestlineKey_Status_Id",
                table: "SeasonalQuestImportRuns",
                columns: new[] { "SourceType", "QuestlineKey", "Status", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuests_QuestlineKey_CanonicalKey",
                table: "SeasonalQuests",
                columns: new[] { "QuestlineKey", "CanonicalKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuests_ImportRunId",
                table: "SeasonalQuests",
                column: "ImportRunId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalWikiPreviews_ExpiresAt",
                table: "SeasonalWikiPreviews",
                column: "ExpiresAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FeatureFlags");

            migrationBuilder.DropTable(
                name: "SeasonalQuestEdges");

            migrationBuilder.DropTable(
                name: "SeasonalWikiPreviews");

            migrationBuilder.DropTable(
                name: "SeasonalQuests");

            migrationBuilder.DropTable(
                name: "SeasonalQuestImportRuns");
        }
    }
}
