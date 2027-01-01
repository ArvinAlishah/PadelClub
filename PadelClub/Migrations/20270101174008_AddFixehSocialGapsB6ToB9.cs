using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PadelClub.Migrations
{
    /// <inheritdoc />
    public partial class AddFixehSocialGapsB6ToB9 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlayerFavorites",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PlayerProfileId = table.Column<int>(type: "int", nullable: false),
                    ClubId = table.Column<int>(type: "int", nullable: true),
                    CourtId = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlayerFavorites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlayerFavorites_Clubs_ClubId",
                        column: x => x.ClubId,
                        principalTable: "Clubs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlayerFavorites_Courts_CourtId",
                        column: x => x.CourtId,
                        principalTable: "Courts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlayerFavorites_PlayerProfiles_PlayerProfileId",
                        column: x => x.PlayerProfileId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlayerFavorites_ClubId",
                table: "PlayerFavorites",
                column: "ClubId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerFavorites_CourtId",
                table: "PlayerFavorites",
                column: "CourtId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerFavorites_PlayerProfileId",
                table: "PlayerFavorites",
                column: "PlayerProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerFavorites_PlayerProfileId_ClubId",
                table: "PlayerFavorites",
                columns: new[] { "PlayerProfileId", "ClubId" },
                unique: true,
                filter: "[ClubId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlayerFavorites_PlayerProfileId_CourtId",
                table: "PlayerFavorites",
                columns: new[] { "PlayerProfileId", "CourtId" },
                unique: true,
                filter: "[CourtId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlayerFavorites");
        }
    }
}
