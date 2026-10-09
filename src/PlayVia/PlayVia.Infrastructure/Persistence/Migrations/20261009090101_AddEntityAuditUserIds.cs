using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddEntityAuditUserIds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "ServerOperations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "ServerOperations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "ServerInstances",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "ServerInstances",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "ServerDefinitionVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "ServerDefinitionVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "ServerDefinitions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "ServerDefinitions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "Secrets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "Secrets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "Games",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "Games",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "DeploymentTargets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "DeploymentTargets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "Artifacts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "Artifacts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedByUserId",
                table: "Agents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedByUserId",
                table: "Agents",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "ServerOperations");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "ServerOperations");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "ServerInstances");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "ServerInstances");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "ServerDefinitions");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "ServerDefinitions");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "Secrets");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "Secrets");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "Games");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "DeploymentTargets");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "DeploymentTargets");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "Artifacts");

            migrationBuilder.DropColumn(
                name: "CreatedByUserId",
                table: "Agents");

            migrationBuilder.DropColumn(
                name: "UpdatedByUserId",
                table: "Agents");
        }
    }
}
