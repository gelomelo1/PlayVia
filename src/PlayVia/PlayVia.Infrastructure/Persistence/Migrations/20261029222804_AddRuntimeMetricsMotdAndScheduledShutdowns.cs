using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRuntimeMetricsMotdAndScheduledShutdowns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ScheduledFor",
                table: "ServerOperations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000102"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000103"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false. Minecraft 1.20.3 or newer (the /tick command).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000104"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false. Minecraft 1.20.3 or newer (the /tick command).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000105"),
                columns: new[] { "Description", "Requirements", "Status" },
                values: new object[] { "Number of chunks currently loaded in all worlds, reported by /paper chunkinfo.", "Loaded chunks requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false. Only Paper reports loaded chunks (/paper chunkinfo, verified on Paper 26.x); Vanilla, Fabric, Quilt, Forge and NeoForge have no command for it, and Purpur is not verified.", "Available" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000106"),
                columns: new[] { "Description", "Requirements" },
                values: new object[] { "Number of entities in loaded chunks of all worlds, counted with /execute if entity @e.", "Loaded entities requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false. Minecraft 1.13 or newer (the /execute command)." });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000109"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000114"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000116"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000117"),
                column: "Requirements",
                value: "server.properties in the itzg/minecraft-server image's data volume, and a package that does not set MOTD (or CUSTOM_SERVER_PROPERTIES) in the environment. Minecraft has no command that changes the MOTD of a running server, so only the motd entry of server.properties is changed and the server is restarted.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000119"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000121"),
                column: "Requirements",
                value: "Requires RCON to be enabled and configured for this server: PlayVia uses the rcon-cli RCON console of the itzg/minecraft-server image, so ENABLE_RCON must not be false. The operator list is read from ops.json in the image's data folder.");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ScheduledFor",
                table: "ServerOperations");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000102"),
                column: "Requirements",
                value: "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000103"),
                column: "Requirements",
                value: "Minecraft 1.20.3 or newer (the /tick command) and The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000104"),
                column: "Requirements",
                value: "Minecraft 1.20.3 or newer (the /tick command) and The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000105"),
                columns: new[] { "Description", "Requirements", "Status" },
                values: new object[] { "Number of chunks currently loaded.", "Minecraft commands do not report loaded chunks. A server-side metrics integration is required and PlayVia does not provide one yet.", "ComingSoon" });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000106"),
                columns: new[] { "Description", "Requirements" },
                values: new object[] { "Number of entities in loaded chunks, counted with /execute if entity @e.", "Minecraft 1.13 or newer (the /execute command) and The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled)." });

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000109"),
                column: "Requirements",
                value: "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000114"),
                column: "Requirements",
                value: "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000116"),
                column: "Requirements",
                value: "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000117"),
                column: "Requirements",
                value: "Minecraft has no console command that changes the MOTD of a running server, so the Minecraft adapter does not implement it. Change it on the Config tab if the server definition exposes it.");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000119"),
                column: "Requirements",
                value: "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).");

            migrationBuilder.UpdateData(
                table: "AdapterFeatures",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000121"),
                column: "Requirements",
                value: "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled). The operator list is read from ops.json in the image's data folder.");

            migrationBuilder.UpdateData(
                table: "GameAdapters",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000001"),
                column: "SupportedGames",
                value: new List<string> { "igdb:121" });
        }
    }
}
