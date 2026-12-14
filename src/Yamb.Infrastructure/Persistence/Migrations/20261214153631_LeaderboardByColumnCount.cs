using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Yamb.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LeaderboardByColumnCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaderboardEntries_Score",
                table: "LeaderboardEntries");

            migrationBuilder.AddColumn<int>(
                name: "ColumnCount",
                table: "LeaderboardEntries",
                type: "INTEGER",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.CreateIndex(
                name: "IX_LeaderboardEntries_ColumnCount_Score",
                table: "LeaderboardEntries",
                columns: new[] { "ColumnCount", "Score" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaderboardEntries_ColumnCount_Score",
                table: "LeaderboardEntries");

            migrationBuilder.DropColumn(
                name: "ColumnCount",
                table: "LeaderboardEntries");

            migrationBuilder.CreateIndex(
                name: "IX_LeaderboardEntries_Score",
                table: "LeaderboardEntries",
                column: "Score",
                descending: new bool[0]);
        }
    }
}
