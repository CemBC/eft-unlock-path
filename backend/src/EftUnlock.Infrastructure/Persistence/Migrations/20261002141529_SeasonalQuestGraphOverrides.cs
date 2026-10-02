using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SeasonalQuestGraphOverrides : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SeasonalQuestEdgeOverrides",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    QuestlineKey = table.Column<string>(type: "varchar", nullable: false),
                    Kind = table.Column<string>(type: "varchar", nullable: false),
                    FromQuestId = table.Column<long>(type: "bigint", nullable: false),
                    ToQuestId = table.Column<long>(type: "bigint", nullable: false),
                    Outcome = table.Column<string>(type: "varchar", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalQuestEdgeOverrides", x => x.Id);
                    table.CheckConstraint("CK_SeasonalQuestEdgeOverrides_Kind", "\"Kind\" IN ('HideSource', 'AddManual')");
                    table.CheckConstraint("CK_SeasonalQuestEdgeOverrides_Outcome", "\"Outcome\" IN ('Normal', 'Choice', 'Failure')");
                    table.ForeignKey(
                        name: "FK_SeasonalQuestEdgeOverrides_SeasonalQuests_FromQuestId",
                        column: x => x.FromQuestId,
                        principalTable: "SeasonalQuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SeasonalQuestEdgeOverrides_SeasonalQuests_ToQuestId",
                        column: x => x.ToQuestId,
                        principalTable: "SeasonalQuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalQuestLayoutOverrides",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    QuestlineKey = table.Column<string>(type: "varchar", nullable: false),
                    QuestId = table.Column<long>(type: "bigint", nullable: false),
                    X = table.Column<double>(type: "double precision", nullable: false),
                    Y = table.Column<double>(type: "double precision", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalQuestLayoutOverrides", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeasonalQuestLayoutOverrides_SeasonalQuests_QuestId",
                        column: x => x.QuestId,
                        principalTable: "SeasonalQuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SeasonalQuestNodeOverrides",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    QuestlineKey = table.Column<string>(type: "varchar", nullable: false),
                    QuestId = table.Column<long>(type: "bigint", nullable: false),
                    TraderTarkovId = table.Column<string>(type: "varchar", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SeasonalQuestNodeOverrides", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SeasonalQuestNodeOverrides_SeasonalQuests_QuestId",
                        column: x => x.QuestId,
                        principalTable: "SeasonalQuests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestEdgeOverrides_FromQuestId",
                table: "SeasonalQuestEdgeOverrides",
                column: "FromQuestId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestEdgeOverrides_QuestlineKey_Kind_FromQuestId_To~",
                table: "SeasonalQuestEdgeOverrides",
                columns: new[] { "QuestlineKey", "Kind", "FromQuestId", "ToQuestId", "Outcome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestEdgeOverrides_ToQuestId",
                table: "SeasonalQuestEdgeOverrides",
                column: "ToQuestId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestLayoutOverrides_QuestId",
                table: "SeasonalQuestLayoutOverrides",
                column: "QuestId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestLayoutOverrides_QuestlineKey_QuestId",
                table: "SeasonalQuestLayoutOverrides",
                columns: new[] { "QuestlineKey", "QuestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestNodeOverrides_QuestId",
                table: "SeasonalQuestNodeOverrides",
                column: "QuestId");

            migrationBuilder.CreateIndex(
                name: "IX_SeasonalQuestNodeOverrides_QuestlineKey_QuestId",
                table: "SeasonalQuestNodeOverrides",
                columns: new[] { "QuestlineKey", "QuestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SeasonalQuestEdgeOverrides");

            migrationBuilder.DropTable(
                name: "SeasonalQuestLayoutOverrides");

            migrationBuilder.DropTable(
                name: "SeasonalQuestNodeOverrides");
        }
    }
}
