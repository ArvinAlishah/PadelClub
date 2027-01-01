using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PadelClub.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderRowVersionAndCoachReviewUnique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CoachReviews_CoachId",
                table: "CoachReviews");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Orders",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            // Remove pre-existing duplicate reviews (keep the oldest row per coach/player)
            // so the unique index can be created without failing on legacy data.
            migrationBuilder.Sql(@"
DELETE r FROM CoachReviews r
INNER JOIN CoachReviews keep
    ON keep.CoachId = r.CoachId
   AND keep.PlayerProfileId = r.PlayerProfileId
   AND keep.Id < r.Id;");

            migrationBuilder.CreateIndex(
                name: "IX_CoachReviews_CoachId_PlayerProfileId",
                table: "CoachReviews",
                columns: new[] { "CoachId", "PlayerProfileId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CoachReviews_CoachId_PlayerProfileId",
                table: "CoachReviews");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Orders");

            migrationBuilder.CreateIndex(
                name: "IX_CoachReviews_CoachId",
                table: "CoachReviews",
                column: "CoachId");
        }
    }
}
