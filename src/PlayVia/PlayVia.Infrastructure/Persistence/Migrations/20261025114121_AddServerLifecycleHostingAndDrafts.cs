using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServerLifecycleHostingAndDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ServerOperations_RequestedByUserId",
                table: "ServerOperations");

            migrationBuilder.RenameColumn(
                name: "Type",
                table: "DeploymentTargets",
                newName: "HostingMode");

            migrationBuilder.AddColumn<string>(
                name: "IssuesJson",
                table: "ServerOperations",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "Stage",
                table: "ServerOperations",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "Queued");

            migrationBuilder.AddColumn<string>(
                name: "StageCode",
                table: "ServerOperations",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "queued");

            migrationBuilder.AddColumn<string>(
                name: "StatusMessage",
                table: "ServerOperations",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RunningSince",
                table: "ServerInstances",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MonitoringConfigurationJson",
                table: "ServerDefinitionVersions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HostingProviderId",
                table: "DeploymentTargets",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "HostingProviders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    Key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HostingProviders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HostingProviders_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_HostingProviders_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ServerDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServerDefinitionVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ConfigurationJson = table.Column<string>(type: "jsonb", nullable: false),
                    HostingMode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeploymentTargetId = table.Column<Guid>(type: "uuid", nullable: true),
                    HostingProviderId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServerDrafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServerDrafts_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerDrafts_AspNetUsers_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServerDrafts_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerDrafts_DeploymentTargets_DeploymentTargetId_OwnerUser~",
                        columns: x => new { x.DeploymentTargetId, x.OwnerUserId },
                        principalTable: "DeploymentTargets",
                        principalColumns: new[] { "Id", "OwnerUserId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServerDrafts_HostingProviders_HostingProviderId",
                        column: x => x.HostingProviderId,
                        principalTable: "HostingProviders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServerDrafts_ServerDefinitionVersions_ServerDefinitionVersi~",
                        column: x => x.ServerDefinitionVersionId,
                        principalTable: "ServerDefinitionVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "HostingProviders",
                columns: new[] { "Id", "CreatedAt", "CreatedByUserId", "IsEnabled", "Key", "Name", "UpdatedAt", "UpdatedByUserId" },
                values: new object[,]
                {
                    { new Guid("019a1a00-0000-7000-8000-000000000001"), new DateTimeOffset(new DateTime(2026, 10, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, false, "aws", "Amazon Web Services", null, null },
                    { new Guid("019a1a00-0000-7000-8000-000000000002"), new DateTimeOffset(new DateTime(2026, 10, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, false, "azure", "Microsoft Azure", null, null },
                    { new Guid("019a1a00-0000-7000-8000-000000000003"), new DateTimeOffset(new DateTime(2026, 10, 25, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, false, "hetzner", "Hetzner", null, null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServerOperations_RequestedByUserId_CreateIdempotencyKey",
                table: "ServerOperations",
                columns: new[] { "RequestedByUserId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL AND \"Type\" = 'Create'");

            migrationBuilder.CreateIndex(
                name: "IX_ServerOperations_ServerInstanceId_Active",
                table: "ServerOperations",
                column: "ServerInstanceId",
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Running')");

            migrationBuilder.CreateIndex(
                name: "IX_DeploymentTargets_HostingProviderId",
                table: "DeploymentTargets",
                column: "HostingProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_DeploymentTargets_OwnerUserId_HostingMode",
                table: "DeploymentTargets",
                columns: new[] { "OwnerUserId", "HostingMode" });

            migrationBuilder.CreateIndex(
                name: "IX_DeploymentTargets_OwnerUserId_Test",
                table: "DeploymentTargets",
                column: "OwnerUserId",
                unique: true,
                filter: "\"HostingMode\" = 'Test'");

            migrationBuilder.CreateIndex(
                name: "IX_HostingProviders_CreatedByUserId",
                table: "HostingProviders",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_HostingProviders_Key",
                table: "HostingProviders",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HostingProviders_UpdatedByUserId",
                table: "HostingProviders",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDrafts_CreatedByUserId",
                table: "ServerDrafts",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDrafts_DeploymentTargetId_OwnerUserId",
                table: "ServerDrafts",
                columns: new[] { "DeploymentTargetId", "OwnerUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServerDrafts_HostingProviderId",
                table: "ServerDrafts",
                column: "HostingProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDrafts_OwnerUserId_CreatedAt",
                table: "ServerDrafts",
                columns: new[] { "OwnerUserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ServerDrafts_ServerDefinitionVersionId",
                table: "ServerDrafts",
                column: "ServerDefinitionVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDrafts_UpdatedByUserId",
                table: "ServerDrafts",
                column: "UpdatedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeploymentTargets_HostingProviders_HostingProviderId",
                table: "DeploymentTargets",
                column: "HostingProviderId",
                principalTable: "HostingProviders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DeploymentTargets_HostingProviders_HostingProviderId",
                table: "DeploymentTargets");

            migrationBuilder.DropTable(
                name: "ServerDrafts");

            migrationBuilder.DropTable(
                name: "HostingProviders");

            migrationBuilder.DropIndex(
                name: "IX_ServerOperations_RequestedByUserId_CreateIdempotencyKey",
                table: "ServerOperations");

            migrationBuilder.DropIndex(
                name: "IX_ServerOperations_ServerInstanceId_Active",
                table: "ServerOperations");

            migrationBuilder.DropIndex(
                name: "IX_DeploymentTargets_HostingProviderId",
                table: "DeploymentTargets");

            migrationBuilder.DropIndex(
                name: "IX_DeploymentTargets_OwnerUserId_HostingMode",
                table: "DeploymentTargets");

            migrationBuilder.DropIndex(
                name: "IX_DeploymentTargets_OwnerUserId_Test",
                table: "DeploymentTargets");

            migrationBuilder.DropColumn(
                name: "IssuesJson",
                table: "ServerOperations");

            migrationBuilder.DropColumn(
                name: "Stage",
                table: "ServerOperations");

            migrationBuilder.DropColumn(
                name: "StageCode",
                table: "ServerOperations");

            migrationBuilder.DropColumn(
                name: "StatusMessage",
                table: "ServerOperations");

            migrationBuilder.DropColumn(
                name: "RunningSince",
                table: "ServerInstances");

            migrationBuilder.DropColumn(
                name: "MonitoringConfigurationJson",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropColumn(
                name: "HostingProviderId",
                table: "DeploymentTargets");

            migrationBuilder.RenameColumn(
                name: "HostingMode",
                table: "DeploymentTargets",
                newName: "Type");

            migrationBuilder.CreateIndex(
                name: "IX_ServerOperations_RequestedByUserId",
                table: "ServerOperations",
                column: "RequestedByUserId");
        }
    }
}
