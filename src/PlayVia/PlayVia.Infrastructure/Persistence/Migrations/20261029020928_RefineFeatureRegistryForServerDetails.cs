using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefineFeatureRegistryForServerDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The container command line is a platform capability, not an adapter
            // feature. Declaring it always failed verification, so no version should
            // reference the retired row; any stray reference is removed with it.
            migrationBuilder.Sql(
                "DELETE FROM \"ServerDefinitionVersionFeatures\" " +
                "WHERE \"AdapterFeatureId\" = '019a2a00-0000-7000-8000-000000000110';");

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000110"));

            migrationBuilder.AddColumn<int>(
                name: "DisplayOrder",
                table: "AdapterFeatures",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "AdapterFeatures",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000101"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 10, "Query" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000102"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 20, "Query" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000103"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 30, "Query" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000104"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 40, "Query" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000105"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 60, "Query" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000106"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 50, "Query" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000107"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 70, "Query" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000108"),
                columns: new[] { "DisplayOrder", "Kind", "Requirements" },
                values: new object[] { 310, "Management", "The itzg/minecraft-server image, which saves the world when it receives a stop signal. Countdown warnings also need the game server console feature." });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000109"),
                columns: new[] { "DisplayOrder", "Kind", "Name" },
                values: new object[] { 100, "Console", "Game server console" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000111"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 300, "Management" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000112"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 290, "Management" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000113"),
                columns: new[] { "DisplayOrder", "Kind" },
                values: new object[] { 280, "Management" });

            migrationBuilder.InsertData(
                table: "AdapterFeatures",
                columns: new[] { "Id", "Category", "CreatedAt", "CreatedByUserId", "Description", "DisplayOrder", "GameAdapterId", "Key", "Kind", "Name", "Requirements", "Status", "Unit", "UpdatedAt", "UpdatedByUserId" },
                values: new object[,]
                {
                    { new Guid("019a2a00-0000-7000-8000-000000000114"), "Players", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Disconnects an online player with a message shown to that player.", 200, new Guid("019a2a00-0000-7000-8000-000000000001"), "player-kick", "Management", "Kick players", "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000115"), "Administration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Sets or removes the password players need to join.", 210, new Guid("019a2a00-0000-7000-8000-000000000001"), "server-password", "Management", "Server password", "Minecraft: Java Edition servers have no join password, so the Minecraft adapter cannot implement this feature. Use the whitelist to restrict who can join.", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000116"), "Players", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Lists, adds and removes whitelisted players and turns whitelist enforcement on or off.", 220, new Guid("019a2a00-0000-7000-8000-000000000001"), "whitelist", "Management", "Whitelist", "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000117"), "Configuration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Changes the message shown in the multiplayer server list.", 230, new Guid("019a2a00-0000-7000-8000-000000000001"), "motd", "Management", "Message of the day", "Minecraft has no console command that changes the MOTD of a running server, so the Minecraft adapter does not implement it. Change it on the Config tab if the server definition exposes it.", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000118"), "Administration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Shows the latest lines of the game server's log.", 240, new Guid("019a2a00-0000-7000-8000-000000000001"), "server-logs", "Management", "Server log", "The itzg/minecraft-server image, which writes the game log to the container output.", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000119"), "Players", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Broadcasts a message to every player or sends a private message to one player.", 250, new Guid("019a2a00-0000-7000-8000-000000000001"), "player-messages", "Management", "Send messages", "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000120"), "Configuration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Changes how many players may be online at the same time.", 260, new Guid("019a2a00-0000-7000-8000-000000000001"), "max-players", "Management", "Maximum player count", "Minecraft reads max-players from server.properties at startup and has no console command to change it, so the Minecraft adapter does not implement it. Change it on the Config tab if the server definition exposes it.", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000121"), "Administration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Lists server operators and grants or revokes operator permissions.", 270, new Guid("019a2a00-0000-7000-8000-000000000001"), "operators", "Management", "Operators", "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled). The operator list is read from ops.json in the image's data folder.", "Available", "", null, null }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000114"));

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000115"));

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000116"));

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000117"));

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000118"));

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000119"));

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000120"));

            migrationBuilder.DeleteData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000121"));

            migrationBuilder.DropColumn(
                name: "DisplayOrder",
                table: "AdapterFeatures");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "AdapterFeatures");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000108"),
                column: "Requirements",
                value: "The itzg/minecraft-server image, which saves the world when it receives a stop signal. Countdown warnings also need the game-commands feature.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000109"),
                column: "Name",
                value: "Game server commands");

            migrationBuilder.InsertData(
                table: "AdapterFeatures",
                columns: new[] { "Id", "Category", "CreatedAt", "CreatedByUserId", "Description", "GameAdapterId", "Key", "Name", "Requirements", "Status", "Unit", "UpdatedAt", "UpdatedByUserId" },
                values: new object[] { new Guid("019a2a00-0000-7000-8000-000000000110"), "Administration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Direct command access to the server container.", new Guid("019a2a00-0000-7000-8000-000000000001"), "container-cli", "Container command line", "Not offered: PlayVia exposes no container or host shell. Use game server commands instead.", "ComingSoon", "", null, null });

            migrationBuilder.UpdateData(
                table: "GameAdapters",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000001"),
                column: "SupportedGames",
                value: new List<string> { "igdb:121" });
        }
    }
}
