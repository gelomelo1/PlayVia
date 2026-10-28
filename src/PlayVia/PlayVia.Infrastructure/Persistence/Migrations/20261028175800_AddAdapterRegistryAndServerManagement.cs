using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAdapterRegistryAndServerManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CancellationRequestedAt",
                table: "ServerOperations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdapterConfigurationJson",
                table: "ServerDefinitionVersions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FeaturesVerifiedAt",
                table: "ServerDefinitionVersions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GameAdapterId",
                table: "ServerDefinitionVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GameAdapters",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Applicability = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SupportedGames = table.Column<List<string>>(type: "text[]", nullable: false, defaultValueSql: "ARRAY[]::text[]"),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GameAdapters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GameAdapters_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_GameAdapters_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ServerBackups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    ServerInstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServerOperationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    IsMock = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServerBackups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServerBackups_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerBackups_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerBackups_ServerInstances_ServerInstanceId",
                        column: x => x.ServerInstanceId,
                        principalTable: "ServerInstances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServerMetricSamples",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                    ServerInstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Metric = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Value = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServerMetricSamples", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServerMetricSamples_ServerInstances_ServerInstanceId",
                        column: x => x.ServerInstanceId,
                        principalTable: "ServerInstances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdapterFeatures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    GameAdapterId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Requirements = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Unit = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdapterFeatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdapterFeatures_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AdapterFeatures_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AdapterFeatures_GameAdapters_GameAdapterId",
                        column: x => x.GameAdapterId,
                        principalTable: "GameAdapters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServerDefinitionVersionFeatures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    ServerDefinitionVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AdapterFeatureId = table.Column<Guid>(type: "uuid", nullable: false),
                    Verification = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServerDefinitionVersionFeatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFeatures_AdapterFeatures_AdapterFeat~",
                        column: x => x.AdapterFeatureId,
                        principalTable: "AdapterFeatures",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFeatures_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFeatures_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFeatures_ServerDefinitionVersions_Se~",
                        column: x => x.ServerDefinitionVersionId,
                        principalTable: "ServerDefinitionVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "GameAdapters",
                columns: new[] { "Id", "Applicability", "CreatedAt", "CreatedByUserId", "Description", "Key", "Name", "Status", "SupportedGames", "UpdatedAt", "UpdatedByUserId" },
                values: new object[] { new Guid("019a2a00-0000-7000-8000-000000000001"), "Minecraft: Java Edition dedicated servers. Runtime features are verified for the itzg/minecraft-server image.", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Integrates Minecraft: Java Edition servers. Each capability is a separate feature that a server definition version must declare and pass verification for.", "minecraft", "Minecraft: Java Edition", "Available", new List<string> { "igdb:121" }, null, null });

            migrationBuilder.InsertData(
                table: "AdapterFeatures",
                columns: new[] { "Id", "Category", "CreatedAt", "CreatedByUserId", "Description", "GameAdapterId", "Key", "Name", "Requirements", "Status", "Unit", "UpdatedAt", "UpdatedByUserId" },
                values: new object[,]
                {
                    { new Guid("019a2a00-0000-7000-8000-000000000101"), "Metrics", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Online and maximum players reported by the Server List Ping protocol.", new Guid("019a2a00-0000-7000-8000-000000000001"), "player-count", "Current player count", "A minecraft-slp game monitor in the version's monitoring configuration.", "Available", "players", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000102"), "Players", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Names of the players currently online, from the server's list command.", new Guid("019a2a00-0000-7000-8000-000000000001"), "player-list", "Player list", "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000103"), "Metrics", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Ticks per second, derived from the /tick query target rate and average tick time.", new Guid("019a2a00-0000-7000-8000-000000000001"), "tps", "Server TPS", "Minecraft 1.20.3 or newer (the /tick command) and The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "ticks/s", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000104"), "Metrics", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Average milliseconds per tick reported by /tick query.", new Guid("019a2a00-0000-7000-8000-000000000001"), "mspt", "Server MSPT", "Minecraft 1.20.3 or newer (the /tick command) and The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "ms", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000105"), "Metrics", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Number of chunks currently loaded.", new Guid("019a2a00-0000-7000-8000-000000000001"), "loaded-chunks", "Loaded chunks", "Minecraft commands do not report loaded chunks. A server-side metrics integration is required and PlayVia does not provide one yet.", "ComingSoon", "chunks", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000106"), "Metrics", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Number of entities in loaded chunks, counted with /execute if entity @e.", new Guid("019a2a00-0000-7000-8000-000000000001"), "loaded-entities", "Loaded entities", "Minecraft 1.13 or newer (the /execute command) and The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "entities", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000107"), "Metrics", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Player counts recorded periodically by PlayVia while the server runs.", new Guid("019a2a00-0000-7000-8000-000000000001"), "player-history", "Player count history", "The player-count feature.", "Available", "players", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000108"), "Lifecycle", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Stops the server with a save-friendly signal, optionally after an in-game five-minute countdown.", new Guid("019a2a00-0000-7000-8000-000000000001"), "graceful-shutdown", "Graceful shutdown", "The itzg/minecraft-server image, which saves the world when it receives a stop signal. Countdown warnings also need the game-commands feature.", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000109"), "Administration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Runs server console commands through the adapter (not a host or container shell).", new Guid("019a2a00-0000-7000-8000-000000000001"), "game-commands", "Game server commands", "The rcon-cli console of the itzg/minecraft-server image (RCON must not be disabled).", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000110"), "Administration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Direct command access to the server container.", new Guid("019a2a00-0000-7000-8000-000000000001"), "container-cli", "Container command line", "Not offered: PlayVia exposes no container or host shell. Use game server commands instead.", "ComingSoon", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000111"), "Configuration", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Changes the version's configuration fields and recreates the container with the same storage.", new Guid("019a2a00-0000-7000-8000-000000000001"), "managed-configuration", "Managed configuration", "The itzg/minecraft-server image, which rewrites server.properties from its environment on every start.", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000112"), "Content", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Uploads mods into a staging folder and activates or deactivates them.", new Guid("019a2a00-0000-7000-8000-000000000001"), "mod-management", "Mod management", "A Fabric, Quilt, Forge or NeoForge distribution on the itzg/minecraft-server image.", "Available", "", null, null },
                    { new Guid("019a2a00-0000-7000-8000-000000000113"), "Content", new DateTimeOffset(new DateTime(2026, 10, 28, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, "Uploads worlds into a staging folder and switches the active world, keeping the previous one.", new Guid("019a2a00-0000-7000-8000-000000000001"), "world-management", "World management", "A single-folder world layout (Vanilla, Fabric, Quilt, Forge or NeoForge) on the itzg/minecraft-server image.", "Available", "", null, null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersions_GameAdapterId",
                table: "ServerDefinitionVersions",
                column: "GameAdapterId");

            migrationBuilder.CreateIndex(
                name: "IX_AdapterFeatures_CreatedByUserId",
                table: "AdapterFeatures",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AdapterFeatures_GameAdapterId_Key",
                table: "AdapterFeatures",
                columns: new[] { "GameAdapterId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdapterFeatures_UpdatedByUserId",
                table: "AdapterFeatures",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GameAdapters_CreatedByUserId",
                table: "GameAdapters",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GameAdapters_Key",
                table: "GameAdapters",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GameAdapters_UpdatedByUserId",
                table: "GameAdapters",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerBackups_CreatedByUserId",
                table: "ServerBackups",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerBackups_ServerInstanceId_CreatedAt",
                table: "ServerBackups",
                columns: new[] { "ServerInstanceId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ServerBackups_UpdatedByUserId",
                table: "ServerBackups",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFeatures_AdapterFeatureId",
                table: "ServerDefinitionVersionFeatures",
                column: "AdapterFeatureId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFeatures_CreatedByUserId",
                table: "ServerDefinitionVersionFeatures",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFeatures_ServerDefinitionVersionId_A~",
                table: "ServerDefinitionVersionFeatures",
                columns: new[] { "ServerDefinitionVersionId", "AdapterFeatureId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFeatures_UpdatedByUserId",
                table: "ServerDefinitionVersionFeatures",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerMetricSamples_ObservedAt",
                table: "ServerMetricSamples",
                column: "ObservedAt");

            migrationBuilder.CreateIndex(
                name: "IX_ServerMetricSamples_ServerInstanceId_Metric_ObservedAt",
                table: "ServerMetricSamples",
                columns: new[] { "ServerInstanceId", "Metric", "ObservedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_ServerDefinitionVersions_GameAdapters_GameAdapterId",
                table: "ServerDefinitionVersions",
                column: "GameAdapterId",
                principalTable: "GameAdapters",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ServerDefinitionVersions_GameAdapters_GameAdapterId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropTable(
                name: "ServerBackups");

            migrationBuilder.DropTable(
                name: "ServerDefinitionVersionFeatures");

            migrationBuilder.DropTable(
                name: "ServerMetricSamples");

            migrationBuilder.DropTable(
                name: "AdapterFeatures");

            migrationBuilder.DropTable(
                name: "GameAdapters");

            migrationBuilder.DropIndex(
                name: "IX_ServerDefinitionVersions_GameAdapterId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropColumn(
                name: "CancellationRequestedAt",
                table: "ServerOperations");

            migrationBuilder.DropColumn(
                name: "AdapterConfigurationJson",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropColumn(
                name: "FeaturesVerifiedAt",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropColumn(
                name: "GameAdapterId",
                table: "ServerDefinitionVersions");
        }
    }
}
