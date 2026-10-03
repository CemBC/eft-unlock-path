using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EftUnlock.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ItemBrowserStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ItemBrowserStats",
                columns: table => new
                {
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    BrowserCategory = table.Column<string>(type: "varchar", nullable: false),
                    ItemType = table.Column<string>(type: "varchar", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    Weight = table.Column<decimal>(type: "numeric", nullable: true),
                    Width = table.Column<int>(type: "integer", nullable: true),
                    Height = table.Column<int>(type: "integer", nullable: true),
                    BasePrice = table.Column<decimal>(type: "numeric", nullable: true),
                    Caliber = table.Column<string>(type: "varchar", nullable: true),
                    Damage = table.Column<decimal>(type: "numeric", nullable: true),
                    PenetrationPower = table.Column<decimal>(type: "numeric", nullable: true),
                    ArmorDamage = table.Column<decimal>(type: "numeric", nullable: true),
                    InitialSpeed = table.Column<decimal>(type: "numeric", nullable: true),
                    FragmentationChance = table.Column<decimal>(type: "numeric", nullable: true),
                    AccuracyModifier = table.Column<decimal>(type: "numeric", nullable: true),
                    RecoilModifier = table.Column<decimal>(type: "numeric", nullable: true),
                    ArmorClass = table.Column<int>(type: "integer", nullable: true),
                    Durability = table.Column<decimal>(type: "numeric", nullable: true),
                    Material = table.Column<string>(type: "varchar", nullable: true),
                    BluntThroughput = table.Column<decimal>(type: "numeric", nullable: true),
                    SpeedPenalty = table.Column<decimal>(type: "numeric", nullable: true),
                    TurnPenalty = table.Column<decimal>(type: "numeric", nullable: true),
                    ErgoPenalty = table.Column<decimal>(type: "numeric", nullable: true),
                    RicochetX = table.Column<decimal>(type: "numeric", nullable: true),
                    RicochetY = table.Column<decimal>(type: "numeric", nullable: true),
                    RicochetZ = table.Column<decimal>(type: "numeric", nullable: true),
                    BlocksHeadset = table.Column<bool>(type: "boolean", nullable: true),
                    Coverage = table.Column<string[]>(type: "text[]", nullable: false),
                    AmbientVolume = table.Column<decimal>(type: "numeric", nullable: true),
                    DistanceModifier = table.Column<decimal>(type: "numeric", nullable: true),
                    Ergonomics = table.Column<decimal>(type: "numeric", nullable: true),
                    RecoilVertical = table.Column<decimal>(type: "numeric", nullable: true),
                    RecoilHorizontal = table.Column<decimal>(type: "numeric", nullable: true),
                    FireRate = table.Column<decimal>(type: "numeric", nullable: true),
                    Uses = table.Column<decimal>(type: "numeric", nullable: true),
                    UseTime = table.Column<decimal>(type: "numeric", nullable: true),
                    Cures = table.Column<string[]>(type: "text[]", nullable: false),
                    PainkillerDuration = table.Column<decimal>(type: "numeric", nullable: true),
                    EnergyImpact = table.Column<decimal>(type: "numeric", nullable: true),
                    HydrationImpact = table.Column<decimal>(type: "numeric", nullable: true),
                    Hitpoints = table.Column<decimal>(type: "numeric", nullable: true),
                    MaxHealPerUse = table.Column<decimal>(type: "numeric", nullable: true),
                    HpCostLightBleeding = table.Column<decimal>(type: "numeric", nullable: true),
                    HpCostHeavyBleeding = table.Column<decimal>(type: "numeric", nullable: true),
                    MinLimbHealth = table.Column<decimal>(type: "numeric", nullable: true),
                    MaxLimbHealth = table.Column<decimal>(type: "numeric", nullable: true),
                    StimEffects = table.Column<string[]>(type: "text[]", nullable: false),
                    Energy = table.Column<decimal>(type: "numeric", nullable: true),
                    Hydration = table.Column<decimal>(type: "numeric", nullable: true),
                    Units = table.Column<decimal>(type: "numeric", nullable: true),
                    Capacity = table.Column<decimal>(type: "numeric", nullable: true),
                    GridDimensions = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemBrowserStats", x => x.ItemId);
                    table.ForeignKey(
                        name: "FK_ItemBrowserStats_Items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "Items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ItemBrowserStats_ArmorClass",
                table: "ItemBrowserStats",
                column: "ArmorClass");

            migrationBuilder.CreateIndex(
                name: "IX_ItemBrowserStats_BrowserCategory_ItemId",
                table: "ItemBrowserStats",
                columns: new[] { "BrowserCategory", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_ItemBrowserStats_Caliber",
                table: "ItemBrowserStats",
                column: "Caliber");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ItemBrowserStats");
        }
    }
}
