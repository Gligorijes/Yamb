using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Yamb.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaderboardMetadataAndGameHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaderboardEntries_GameId_Participants",
                table: "LeaderboardEntries");

            migrationBuilder.AddColumn<int>(
                name: "DiceCount",
                table: "LeaderboardEntries",
                type: "INTEGER",
                nullable: false,
                defaultValue: 6);

            migrationBuilder.AddColumn<int>(
                name: "Mode",
                table: "LeaderboardEntries",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "GameHistory",
                columns: table => new
                {
                    GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Mode = table.Column<int>(type: "INTEGER", nullable: false),
                    ColumnCount = table.Column<int>(type: "INTEGER", nullable: false),
                    DiceCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PlayersJson = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameHistory", x => x.GameId);
                });

            migrationBuilder.Sql(
                "DELETE FROM \"LeaderboardEntries\" " +
                "WHERE \"GameId\" IS NOT NULL AND rowid NOT IN (" +
                "SELECT MIN(rowid) FROM \"LeaderboardEntries\" WHERE \"GameId\" IS NOT NULL " +
                "GROUP BY \"GameId\", \"PlayerName\")");

            migrationBuilder.CreateIndex(
                name: "IX_LeaderboardEntries_ColumnCount_DiceCount_Mode_Score",
                table: "LeaderboardEntries",
                columns: new[] { "ColumnCount", "DiceCount", "Mode", "Score" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaderboardEntries_GameId_Participants",
                table: "LeaderboardEntries",
                columns: new[] { "GameId", "PlayerName" },
                unique: true,
                filter: "\"GameId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GameHistory_CompletedAt",
                table: "GameHistory",
                column: "CompletedAt",
                descending: new bool[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GameHistory");

            migrationBuilder.DropIndex(
                name: "IX_LeaderboardEntries_ColumnCount_DiceCount_Mode_Score",
                table: "LeaderboardEntries");

            migrationBuilder.DropIndex(
                name: "IX_LeaderboardEntries_GameId_Participants",
                table: "LeaderboardEntries");

            migrationBuilder.DropColumn(
                name: "DiceCount",
                table: "LeaderboardEntries");

            migrationBuilder.DropColumn(
                name: "Mode",
                table: "LeaderboardEntries");

            migrationBuilder.CreateIndex(
                name: "IX_LeaderboardEntries_GameId_Participants",
                table: "LeaderboardEntries",
                columns: new[] { "GameId", "PlayerName" });
        }
    }
}
