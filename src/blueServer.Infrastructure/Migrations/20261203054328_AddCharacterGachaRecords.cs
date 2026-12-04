using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace blueServer.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCharacterGachaRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CharacterGachaRecords",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PlayerId = table.Column<long>(type: "bigint", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnedCharacterId = table.Column<long>(type: "bigint", nullable: false),
                    CharacterTemplateId = table.Column<int>(type: "integer", nullable: false),
                    CharacterName = table.Column<string>(type: "text", nullable: false),
                    Rarity = table.Column<int>(type: "integer", nullable: false),
                    CostGem = table.Column<int>(type: "integer", nullable: false),
                    RemainingGem = table.Column<int>(type: "integer", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CharacterGachaRecords", x => x.Id);
                    table.CheckConstraint("CK_CharacterGachaRecords_BalanceBefore_Range", "\"RemainingGem\"::bigint + \"CostGem\" <= 2147483647");
                    table.CheckConstraint("CK_CharacterGachaRecords_CharacterName_NotEmpty", "length(btrim(\"CharacterName\")) > 0");
                    table.CheckConstraint("CK_CharacterGachaRecords_CostGem_Positive", "\"CostGem\" > 0");
                    table.CheckConstraint("CK_CharacterGachaRecords_Rarity_Positive", "\"Rarity\" > 0");
                    table.CheckConstraint("CK_CharacterGachaRecords_RemainingGem_NonNegative", "\"RemainingGem\" >= 0");
                    table.CheckConstraint("CK_CharacterGachaRecords_RequestId_NotEmpty", "\"RequestId\" <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "FK_CharacterGachaRecords_CharacterTemplates_CharacterTemplateId",
                        column: x => x.CharacterTemplateId,
                        principalTable: "CharacterTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CharacterGachaRecords_OwnedCharacters_OwnedCharacterId",
                        column: x => x.OwnedCharacterId,
                        principalTable: "OwnedCharacters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CharacterGachaRecords_Players_PlayerId",
                        column: x => x.PlayerId,
                        principalTable: "Players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CharacterGachaRecords_CharacterTemplateId",
                table: "CharacterGachaRecords",
                column: "CharacterTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_CharacterGachaRecords_OwnedCharacterId",
                table: "CharacterGachaRecords",
                column: "OwnedCharacterId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CharacterGachaRecords_PlayerId_ProcessedAt_Id",
                table: "CharacterGachaRecords",
                columns: new[] { "PlayerId", "ProcessedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_CharacterGachaRecords_PlayerId_RequestId",
                table: "CharacterGachaRecords",
                columns: new[] { "PlayerId", "RequestId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CharacterGachaRecords");
        }
    }
}
