using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PadelClub.Migrations
{
    /// <inheritdoc />
    public partial class ProfilePrefsMatchResultsCoachReviewUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CoachReviews_CoachId",
                table: "CoachReviews");

            migrationBuilder.AddColumn<int>(
                name: "DominantHand",
                table: "PlayerProfiles",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreferredSide",
                table: "PlayerProfiles",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MatchResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MatchId = table.Column<int>(type: "int", nullable: false),
                    RecordedByPlayerProfileId = table.Column<int>(type: "int", nullable: false),
                    WinnerTeam = table.Column<int>(type: "int", nullable: false),
                    RecordedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchResults_Matches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "Matches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MatchResults_PlayerProfiles_RecordedByPlayerProfileId",
                        column: x => x.RecordedByPlayerProfileId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MatchResultPlayers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MatchResultId = table.Column<int>(type: "int", nullable: false),
                    PlayerProfileId = table.Column<int>(type: "int", nullable: false),
                    Team = table.Column<int>(type: "int", nullable: false),
                    IsWinner = table.Column<bool>(type: "bit", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchResultPlayers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MatchResultPlayers_MatchResults_MatchResultId",
                        column: x => x.MatchResultId,
                        principalTable: "MatchResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MatchResultPlayers_PlayerProfiles_PlayerProfileId",
                        column: x => x.PlayerProfileId,
                        principalTable: "PlayerProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MatchResultSets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MatchResultId = table.Column<int>(type: "int", nullable: false),
                    SetNumber = table.Column<int>(type: "int", nullable: false),
                    TeamAGames = table.Column<int>(type: "int", nullable: false),
                    TeamBGames = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MatchResultSets", x => x.Id);
                    table.CheckConstraint("CK_MatchResultSets_Games", "[TeamAGames] BETWEEN 0 AND 20 AND [TeamBGames] BETWEEN 0 AND 20");
                    table.ForeignKey(
                        name: "FK_MatchResultSets_MatchResults_MatchResultId",
                        column: x => x.MatchResultId,
                        principalTable: "MatchResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CoachReviews_CoachId_PlayerProfileId",
                table: "CoachReviews",
                columns: new[] { "CoachId", "PlayerProfileId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MatchResultPlayers_MatchResultId_PlayerProfileId",
                table: "MatchResultPlayers",
                columns: new[] { "MatchResultId", "PlayerProfileId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MatchResultPlayers_PlayerProfileId",
                table: "MatchResultPlayers",
                column: "PlayerProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchResults_MatchId",
                table: "MatchResults",
                column: "MatchId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MatchResults_RecordedByPlayerProfileId",
                table: "MatchResults",
                column: "RecordedByPlayerProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_MatchResultSets_MatchResultId_SetNumber",
                table: "MatchResultSets",
                columns: new[] { "MatchResultId", "SetNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MatchResultPlayers");

            migrationBuilder.DropTable(
                name: "MatchResultSets");

            migrationBuilder.DropTable(
                name: "MatchResults");

            migrationBuilder.DropIndex(
                name: "IX_CoachReviews_CoachId_PlayerProfileId",
                table: "CoachReviews");

            migrationBuilder.DropColumn(
                name: "DominantHand",
                table: "PlayerProfiles");

            migrationBuilder.DropColumn(
                name: "PreferredSide",
                table: "PlayerProfiles");

            migrationBuilder.CreateIndex(
                name: "IX_CoachReviews_CoachId",
                table: "CoachReviews",
                column: "CoachId");
        }
    }
}
