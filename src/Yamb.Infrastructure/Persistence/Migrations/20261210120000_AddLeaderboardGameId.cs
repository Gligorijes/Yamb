using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Yamb.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaderboardGameId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "GameId",
                table: "LeaderboardEntries",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaderboardEntries_GameId_Participants",
                table: "LeaderboardEntries",
                columns: new[] { "GameId", "PlayerName" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LeaderboardEntries_GameId_Participants",
                table: "LeaderboardEntries");

            migrationBuilder.DropColumn(
                name: "GameId",
                table: "LeaderboardEntries");
        }
    }
}
