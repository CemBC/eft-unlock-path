using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialPersistence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Items",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TarkovId = table.Column<string>(type: "varchar", nullable: false),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    ShortName = table.Column<string>(type: "text", nullable: true),
                    IconUrl = table.Column<string>(type: "text", nullable: true),
                    Category = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Items", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SourceSnapshots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Endpoint = table.Column<string>(type: "varchar", nullable: false),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    Locale = table.Column<string>(type: "varchar", nullable: true),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    Hash = table.Column<string>(type: "varchar", nullable: false),
                    FetchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SourceSnapshots", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SyncRuns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<string>(type: "varchar", nullable: false),
                    SourceHash = table.Column<string>(type: "text", nullable: true),
                    Error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyncRuns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Traders",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TarkovId = table.Column<string>(type: "varchar", nullable: false),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    ImageUrl = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Traders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Tasks",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TarkovId = table.Column<string>(type: "varchar", nullable: false),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    TraderId = table.Column<long>(type: "bigint", nullable: true),
                    MinPlayerLevel = table.Column<int>(type: "integer", nullable: true),
                    Faction = table.Column<string>(type: "varchar", nullable: true),
                    WikiUrl = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tasks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Tasks_Traders_TraderId",
                        column: x => x.TraderId,
                        principalTable: "Traders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaskDialogueRequirements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    SourceConditionId = table.Column<string>(type: "varchar", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskDialogueRequirements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskDialogueRequirements_Tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TaskGlobalVariableRequirements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    SourceConditionId = table.Column<string>(type: "varchar", nullable: false),
                    VariableId = table.Column<string>(type: "varchar", nullable: false),
                    CompareMethod = table.Column<string>(type: "varchar", nullable: false),
                    Value = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskGlobalVariableRequirements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskGlobalVariableRequirements_Tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TaskPrerequisites",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    RequiredTaskId = table.Column<long>(type: "bigint", nullable: false),
                    RequiredStatuses = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskPrerequisites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskPrerequisites_Tasks_RequiredTaskId",
                        column: x => x.RequiredTaskId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TaskPrerequisites_Tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaskTraderRequirements",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SourceRequirementId = table.Column<string>(type: "varchar", nullable: true),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    TraderId = table.Column<long>(type: "bigint", nullable: false),
                    RequirementType = table.Column<string>(type: "varchar", nullable: false),
                    CompareMethod = table.Column<string>(type: "varchar", nullable: false),
                    Value = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskTraderRequirements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskTraderRequirements_Tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TaskTraderRequirements_Traders_TraderId",
                        column: x => x.TraderId,
                        principalTable: "Traders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TraderOffers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    SourceType = table.Column<string>(type: "varchar", nullable: false),
                    ExternalOfferId = table.Column<string>(type: "varchar", nullable: true),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    OfferedItemId = table.Column<long>(type: "bigint", nullable: false),
                    TraderId = table.Column<long>(type: "bigint", nullable: false),
                    MinTraderLevel = table.Column<int>(type: "integer", nullable: false),
                    TaskUnlockId = table.Column<long>(type: "bigint", nullable: false),
                    CurrencyItemId = table.Column<long>(type: "bigint", nullable: true),
                    BuyLimit = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TraderOffers", x => x.Id);
                    table.CheckConstraint("CK_TraderOffers_SourceIdentity", "(\"SourceType\" = 'MoneySale' AND \"ExternalOfferId\" IS NULL AND \"CurrencyItemId\" IS NOT NULL) OR (\"SourceType\" = 'Barter' AND \"ExternalOfferId\" IS NOT NULL AND \"CurrencyItemId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_TraderOffers_Items_CurrencyItemId",
                        column: x => x.CurrencyItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TraderOffers_Items_OfferedItemId",
                        column: x => x.OfferedItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TraderOffers_Tasks_TaskUnlockId",
                        column: x => x.TaskUnlockId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TraderOffers_Traders_TraderId",
                        column: x => x.TraderId,
                        principalTable: "Traders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TaskDialogueRequirementTraders",
                columns: table => new
                {
                    DialogueRequirementId = table.Column<long>(type: "bigint", nullable: false),
                    TraderId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskDialogueRequirementTraders", x => new { x.DialogueRequirementId, x.TraderId });
                    table.ForeignKey(
                        name: "FK_TaskDialogueRequirementTraders_TaskDialogueRequirements_Dia~",
                        column: x => x.DialogueRequirementId,
                        principalTable: "TaskDialogueRequirements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TaskDialogueRequirementTraders_Traders_TraderId",
                        column: x => x.TraderId,
                        principalTable: "Traders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Items_GameMode_TarkovId",
                table: "Items",
                columns: new[] { "GameMode", "TarkovId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Items_Name",
                table: "Items",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_TaskDialogueRequirements_TaskId_SourceConditionId",
                table: "TaskDialogueRequirements",
                columns: new[] { "TaskId", "SourceConditionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskDialogueRequirementTraders_TraderId",
                table: "TaskDialogueRequirementTraders",
                column: "TraderId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskGlobalVariableRequirements_TaskId_SourceConditionId",
                table: "TaskGlobalVariableRequirements",
                columns: new[] { "TaskId", "SourceConditionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskPrerequisites_RequiredTaskId",
                table: "TaskPrerequisites",
                column: "RequiredTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskPrerequisites_TaskId_RequiredTaskId",
                table: "TaskPrerequisites",
                columns: new[] { "TaskId", "RequiredTaskId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_GameMode_TarkovId",
                table: "Tasks",
                columns: new[] { "GameMode", "TarkovId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_TraderId",
                table: "Tasks",
                column: "TraderId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskTraderRequirements_TaskId",
                table: "TaskTraderRequirements",
                column: "TaskId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskTraderRequirements_TraderId",
                table: "TaskTraderRequirements",
                column: "TraderId");

            migrationBuilder.CreateIndex(
                name: "IX_TraderOffers_CurrencyItemId",
                table: "TraderOffers",
                column: "CurrencyItemId");

            migrationBuilder.CreateIndex(
                name: "IX_TraderOffers_OfferedItemId",
                table: "TraderOffers",
                column: "OfferedItemId");

            migrationBuilder.CreateIndex(
                name: "IX_TraderOffers_TaskUnlockId",
                table: "TraderOffers",
                column: "TaskUnlockId");

            migrationBuilder.CreateIndex(
                name: "IX_TraderOffers_TraderId",
                table: "TraderOffers",
                column: "TraderId");

            migrationBuilder.CreateIndex(
                name: "UX_TraderOffers_BarterIdentity",
                table: "TraderOffers",
                columns: new[] { "GameMode", "ExternalOfferId" },
                unique: true,
                filter: "\"SourceType\" = 'Barter'");

            migrationBuilder.CreateIndex(
                name: "UX_TraderOffers_MoneySaleIdentity",
                table: "TraderOffers",
                columns: new[] { "GameMode", "OfferedItemId", "TraderId", "MinTraderLevel", "TaskUnlockId", "CurrencyItemId" },
                unique: true,
                filter: "\"SourceType\" = 'MoneySale'");

            migrationBuilder.CreateIndex(
                name: "IX_Traders_GameMode_TarkovId",
                table: "Traders",
                columns: new[] { "GameMode", "TarkovId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SourceSnapshots");

            migrationBuilder.DropTable(
                name: "SyncRuns");

            migrationBuilder.DropTable(
                name: "TaskDialogueRequirementTraders");

            migrationBuilder.DropTable(
                name: "TaskGlobalVariableRequirements");

            migrationBuilder.DropTable(
                name: "TaskPrerequisites");

            migrationBuilder.DropTable(
                name: "TaskTraderRequirements");

            migrationBuilder.DropTable(
                name: "TraderOffers");

            migrationBuilder.DropTable(
                name: "TaskDialogueRequirements");

            migrationBuilder.DropTable(
                name: "Items");

            migrationBuilder.DropTable(
                name: "Tasks");

            migrationBuilder.DropTable(
                name: "Traders");
        }
    }
}
