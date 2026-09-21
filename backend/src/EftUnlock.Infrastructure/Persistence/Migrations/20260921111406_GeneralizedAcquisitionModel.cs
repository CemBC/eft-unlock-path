using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GeneralizedAcquisitionModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_TraderOffers_MoneySaleIdentity",
                table: "TraderOffers");

            migrationBuilder.AlterColumn<long>(
                name: "TaskUnlockId",
                table: "TraderOffers",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<decimal>(
                name: "OutputQuantity",
                table: "TraderOffers",
                type: "numeric",
                nullable: false,
                defaultValue: 1m);

            migrationBuilder.AddColumn<decimal>(
                name: "Price",
                table: "TraderOffers",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RestockAmount",
                table: "TraderOffers",
                type: "numeric",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HideoutStations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TarkovId = table.Column<string>(type: "varchar", nullable: false),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HideoutStations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TaskItemRewards",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    RewardState = table.Column<string>(type: "varchar", nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskItemRewards", x => x.Id);
                    table.CheckConstraint("CK_TaskItemRewards_RewardState", "\"RewardState\" IN ('Start', 'Finish')");
                    table.ForeignKey(
                        name: "FK_TaskItemRewards_Items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TaskItemRewards_Tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TaskObjectives",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TaskId = table.Column<long>(type: "bigint", nullable: false),
                    ObjectiveId = table.Column<string>(type: "varchar", nullable: false),
                    ObjectiveType = table.Column<string>(type: "varchar", nullable: false),
                    RawPayload = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskObjectives", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskObjectives_Tasks_TaskId",
                        column: x => x.TaskId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TraderOfferCosts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TraderOfferId = table.Column<long>(type: "bigint", nullable: false),
                    RequiredItemId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TraderOfferCosts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TraderOfferCosts_Items_RequiredItemId",
                        column: x => x.RequiredItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TraderOfferCosts_TraderOffers_TraderOfferId",
                        column: x => x.TraderOfferId,
                        principalTable: "TraderOffers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Crafts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ExternalCraftId = table.Column<string>(type: "varchar", nullable: false),
                    GameMode = table.Column<string>(type: "varchar", nullable: false),
                    OutputItemId = table.Column<long>(type: "bigint", nullable: false),
                    OutputQuantity = table.Column<decimal>(type: "numeric", nullable: false),
                    TaskUnlockId = table.Column<long>(type: "bigint", nullable: true),
                    HideoutStationId = table.Column<long>(type: "bigint", nullable: false),
                    StationLevel = table.Column<int>(type: "integer", nullable: false),
                    DurationSeconds = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Crafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Crafts_HideoutStations_HideoutStationId",
                        column: x => x.HideoutStationId,
                        principalTable: "HideoutStations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Crafts_Items_OutputItemId",
                        column: x => x.OutputItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Crafts_Tasks_TaskUnlockId",
                        column: x => x.TaskUnlockId,
                        principalTable: "Tasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CraftInputs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CraftId = table.Column<long>(type: "bigint", nullable: false),
                    RequiredItemId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    IsTool = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CraftInputs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CraftInputs_Crafts_CraftId",
                        column: x => x.CraftId,
                        principalTable: "Crafts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CraftInputs_Items_RequiredItemId",
                        column: x => x.RequiredItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TraderOffers_MoneySaleLookup",
                table: "TraderOffers",
                columns: new[] { "GameMode", "OfferedItemId", "TraderId", "MinTraderLevel", "TaskUnlockId", "CurrencyItemId" },
                filter: "\"SourceType\" = 'MoneySale'");

            migrationBuilder.CreateIndex(
                name: "IX_CraftInputs_CraftId",
                table: "CraftInputs",
                column: "CraftId");

            migrationBuilder.CreateIndex(
                name: "IX_CraftInputs_RequiredItemId",
                table: "CraftInputs",
                column: "RequiredItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Crafts_GameMode_ExternalCraftId",
                table: "Crafts",
                columns: new[] { "GameMode", "ExternalCraftId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Crafts_HideoutStationId",
                table: "Crafts",
                column: "HideoutStationId");

            migrationBuilder.CreateIndex(
                name: "IX_Crafts_OutputItemId",
                table: "Crafts",
                column: "OutputItemId");

            migrationBuilder.CreateIndex(
                name: "IX_Crafts_TaskUnlockId",
                table: "Crafts",
                column: "TaskUnlockId");

            migrationBuilder.CreateIndex(
                name: "IX_HideoutStations_GameMode_TarkovId",
                table: "HideoutStations",
                columns: new[] { "GameMode", "TarkovId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TaskItemRewards_ItemId",
                table: "TaskItemRewards",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskItemRewards_TaskId",
                table: "TaskItemRewards",
                column: "TaskId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskObjectives_TaskId_ObjectiveId",
                table: "TaskObjectives",
                columns: new[] { "TaskId", "ObjectiveId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TraderOfferCosts_RequiredItemId",
                table: "TraderOfferCosts",
                column: "RequiredItemId");

            migrationBuilder.CreateIndex(
                name: "IX_TraderOfferCosts_TraderOfferId",
                table: "TraderOfferCosts",
                column: "TraderOfferId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CraftInputs");

            migrationBuilder.DropTable(
                name: "TaskItemRewards");

            migrationBuilder.DropTable(
                name: "TaskObjectives");

            migrationBuilder.DropTable(
                name: "TraderOfferCosts");

            migrationBuilder.DropTable(
                name: "Crafts");

            migrationBuilder.DropTable(
                name: "HideoutStations");

            migrationBuilder.DropIndex(
                name: "IX_TraderOffers_MoneySaleLookup",
                table: "TraderOffers");

            migrationBuilder.DropColumn(
                name: "OutputQuantity",
                table: "TraderOffers");

            migrationBuilder.DropColumn(
                name: "Price",
                table: "TraderOffers");

            migrationBuilder.DropColumn(
                name: "RestockAmount",
                table: "TraderOffers");

            // A downgrade returns to the original quest-gated-only model. Rows that
            // cannot exist there must be removed before restoring NOT NULL/unique.
            migrationBuilder.Sql("DELETE FROM \"TraderOffers\" WHERE \"TaskUnlockId\" IS NULL;");
            migrationBuilder.Sql("""
                DELETE FROM "TraderOffers" AS duplicate
                USING "TraderOffers" AS retained
                WHERE duplicate."SourceType" = 'MoneySale'
                  AND retained."SourceType" = 'MoneySale'
                  AND duplicate."Id" > retained."Id"
                  AND duplicate."GameMode" = retained."GameMode"
                  AND duplicate."OfferedItemId" = retained."OfferedItemId"
                  AND duplicate."TraderId" = retained."TraderId"
                  AND duplicate."MinTraderLevel" = retained."MinTraderLevel"
                  AND duplicate."TaskUnlockId" = retained."TaskUnlockId"
                  AND duplicate."CurrencyItemId" = retained."CurrencyItemId";
                """);

            migrationBuilder.AlterColumn<long>(
                name: "TaskUnlockId",
                table: "TraderOffers",
                type: "bigint",
                nullable: false,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_TraderOffers_MoneySaleIdentity",
                table: "TraderOffers",
                columns: new[] { "GameMode", "OfferedItemId", "TraderId", "MinTraderLevel", "TaskUnlockId", "CurrencyItemId" },
                unique: true,
                filter: "\"SourceType\" = 'MoneySale'");
        }
    }
}
