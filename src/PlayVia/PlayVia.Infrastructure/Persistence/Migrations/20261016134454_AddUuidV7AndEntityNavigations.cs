using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUuidV7AndEntityNavigations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ServerOperations_AspNetUsers_RequestedByUserId",
                table: "ServerOperations");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerOperations",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerInstances",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerDefinitionVersions",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerDefinitions",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Secrets",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "PendingRegistrations",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Games",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "DeploymentTargets",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "AspNetUsers",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "AspNetRoles",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Artifacts",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Agents",
                type: "uuid",
                nullable: false,
                defaultValueSql: "uuidv7()",
                oldClrType: typeof(Guid),
                oldType: "uuid");

            foreach (var tableName in new[]
                     {
                         "Agents",
                         "Artifacts",
                         "DeploymentTargets",
                         "Games",
                         "Secrets",
                         "ServerDefinitions",
                         "ServerDefinitionVersions",
                         "ServerInstances",
                         "ServerOperations"
                     })
            {
                migrationBuilder.Sql($"""
                    UPDATE "{tableName}" AS audit_entity
                    SET "CreatedByUserId" = CASE
                            WHEN EXISTS (
                                SELECT 1
                                FROM "AspNetUsers" AS audit_user
                                WHERE audit_user."Id" = audit_entity."CreatedByUserId")
                            THEN audit_entity."CreatedByUserId"
                            ELSE NULL
                        END,
                        "UpdatedByUserId" = CASE
                            WHEN EXISTS (
                                SELECT 1
                                FROM "AspNetUsers" AS audit_user
                                WHERE audit_user."Id" = audit_entity."UpdatedByUserId")
                            THEN audit_entity."UpdatedByUserId"
                            ELSE NULL
                        END
                    WHERE ("CreatedByUserId" IS NOT NULL AND NOT EXISTS (
                               SELECT 1
                               FROM "AspNetUsers" AS audit_user
                               WHERE audit_user."Id" = audit_entity."CreatedByUserId"))
                       OR ("UpdatedByUserId" IS NOT NULL AND NOT EXISTS (
                               SELECT 1
                               FROM "AspNetUsers" AS audit_user
                               WHERE audit_user."Id" = audit_entity."UpdatedByUserId"));
                    """);
            }

            migrationBuilder.CreateIndex(
                name: "IX_ServerOperations_CreatedByUserId",
                table: "ServerOperations",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerOperations_UpdatedByUserId",
                table: "ServerOperations",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerInstances_CreatedByUserId",
                table: "ServerInstances",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerInstances_UpdatedByUserId",
                table: "ServerInstances",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersions_CreatedByUserId",
                table: "ServerDefinitionVersions",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersions_UpdatedByUserId",
                table: "ServerDefinitionVersions",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitions_CreatedByUserId",
                table: "ServerDefinitions",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitions_UpdatedByUserId",
                table: "ServerDefinitions",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Secrets_CreatedByUserId",
                table: "Secrets",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Secrets_UpdatedByUserId",
                table: "Secrets",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Games_CreatedByUserId",
                table: "Games",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Games_UpdatedByUserId",
                table: "Games",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DeploymentTargets_CreatedByUserId",
                table: "DeploymentTargets",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DeploymentTargets_UpdatedByUserId",
                table: "DeploymentTargets",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_CreatedByUserId",
                table: "Artifacts",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Artifacts_UpdatedByUserId",
                table: "Artifacts",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Agents_CreatedByUserId",
                table: "Agents",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Agents_UpdatedByUserId",
                table: "Agents",
                column: "UpdatedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Agents_AspNetUsers_CreatedByUserId",
                table: "Agents",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Agents_AspNetUsers_UpdatedByUserId",
                table: "Agents",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Artifacts_AspNetUsers_CreatedByUserId",
                table: "Artifacts",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Artifacts_AspNetUsers_UpdatedByUserId",
                table: "Artifacts",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_DeploymentTargets_AspNetUsers_CreatedByUserId",
                table: "DeploymentTargets",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_DeploymentTargets_AspNetUsers_UpdatedByUserId",
                table: "DeploymentTargets",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Games_AspNetUsers_CreatedByUserId",
                table: "Games",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Games_AspNetUsers_UpdatedByUserId",
                table: "Games",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Secrets_AspNetUsers_CreatedByUserId",
                table: "Secrets",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_Secrets_AspNetUsers_UpdatedByUserId",
                table: "Secrets",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerDefinitions_AspNetUsers_CreatedByUserId",
                table: "ServerDefinitions",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerDefinitions_AspNetUsers_UpdatedByUserId",
                table: "ServerDefinitions",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerDefinitionVersions_AspNetUsers_CreatedByUserId",
                table: "ServerDefinitionVersions",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerDefinitionVersions_AspNetUsers_UpdatedByUserId",
                table: "ServerDefinitionVersions",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerInstances_AspNetUsers_CreatedByUserId",
                table: "ServerInstances",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerInstances_AspNetUsers_UpdatedByUserId",
                table: "ServerInstances",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerOperations_AspNetUsers_CreatedByUserId",
                table: "ServerOperations",
                column: "CreatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerOperations_AspNetUsers_RequestedByUserId",
                table: "ServerOperations",
                column: "RequestedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ServerOperations_AspNetUsers_UpdatedByUserId",
                table: "ServerOperations",
                column: "UpdatedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Agents_AspNetUsers_CreatedByUserId",
                table: "Agents");

            migrationBuilder.DropForeignKey(
                name: "FK_Agents_AspNetUsers_UpdatedByUserId",
                table: "Agents");

            migrationBuilder.DropForeignKey(
                name: "FK_Artifacts_AspNetUsers_CreatedByUserId",
                table: "Artifacts");

            migrationBuilder.DropForeignKey(
                name: "FK_Artifacts_AspNetUsers_UpdatedByUserId",
                table: "Artifacts");

            migrationBuilder.DropForeignKey(
                name: "FK_DeploymentTargets_AspNetUsers_CreatedByUserId",
                table: "DeploymentTargets");

            migrationBuilder.DropForeignKey(
                name: "FK_DeploymentTargets_AspNetUsers_UpdatedByUserId",
                table: "DeploymentTargets");

            migrationBuilder.DropForeignKey(
                name: "FK_Games_AspNetUsers_CreatedByUserId",
                table: "Games");

            migrationBuilder.DropForeignKey(
                name: "FK_Games_AspNetUsers_UpdatedByUserId",
                table: "Games");

            migrationBuilder.DropForeignKey(
                name: "FK_Secrets_AspNetUsers_CreatedByUserId",
                table: "Secrets");

            migrationBuilder.DropForeignKey(
                name: "FK_Secrets_AspNetUsers_UpdatedByUserId",
                table: "Secrets");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerDefinitions_AspNetUsers_CreatedByUserId",
                table: "ServerDefinitions");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerDefinitions_AspNetUsers_UpdatedByUserId",
                table: "ServerDefinitions");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerDefinitionVersions_AspNetUsers_CreatedByUserId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerDefinitionVersions_AspNetUsers_UpdatedByUserId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerInstances_AspNetUsers_CreatedByUserId",
                table: "ServerInstances");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerInstances_AspNetUsers_UpdatedByUserId",
                table: "ServerInstances");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerOperations_AspNetUsers_CreatedByUserId",
                table: "ServerOperations");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerOperations_AspNetUsers_RequestedByUserId",
                table: "ServerOperations");

            migrationBuilder.DropForeignKey(
                name: "FK_ServerOperations_AspNetUsers_UpdatedByUserId",
                table: "ServerOperations");

            migrationBuilder.DropIndex(
                name: "IX_ServerOperations_CreatedByUserId",
                table: "ServerOperations");

            migrationBuilder.DropIndex(
                name: "IX_ServerOperations_UpdatedByUserId",
                table: "ServerOperations");

            migrationBuilder.DropIndex(
                name: "IX_ServerInstances_CreatedByUserId",
                table: "ServerInstances");

            migrationBuilder.DropIndex(
                name: "IX_ServerInstances_UpdatedByUserId",
                table: "ServerInstances");

            migrationBuilder.DropIndex(
                name: "IX_ServerDefinitionVersions_CreatedByUserId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropIndex(
                name: "IX_ServerDefinitionVersions_UpdatedByUserId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropIndex(
                name: "IX_ServerDefinitions_CreatedByUserId",
                table: "ServerDefinitions");

            migrationBuilder.DropIndex(
                name: "IX_ServerDefinitions_UpdatedByUserId",
                table: "ServerDefinitions");

            migrationBuilder.DropIndex(
                name: "IX_Secrets_CreatedByUserId",
                table: "Secrets");

            migrationBuilder.DropIndex(
                name: "IX_Secrets_UpdatedByUserId",
                table: "Secrets");

            migrationBuilder.DropIndex(
                name: "IX_Games_CreatedByUserId",
                table: "Games");

            migrationBuilder.DropIndex(
                name: "IX_Games_UpdatedByUserId",
                table: "Games");

            migrationBuilder.DropIndex(
                name: "IX_DeploymentTargets_CreatedByUserId",
                table: "DeploymentTargets");

            migrationBuilder.DropIndex(
                name: "IX_DeploymentTargets_UpdatedByUserId",
                table: "DeploymentTargets");

            migrationBuilder.DropIndex(
                name: "IX_Artifacts_CreatedByUserId",
                table: "Artifacts");

            migrationBuilder.DropIndex(
                name: "IX_Artifacts_UpdatedByUserId",
                table: "Artifacts");

            migrationBuilder.DropIndex(
                name: "IX_Agents_CreatedByUserId",
                table: "Agents");

            migrationBuilder.DropIndex(
                name: "IX_Agents_UpdatedByUserId",
                table: "Agents");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerOperations",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerInstances",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerDefinitionVersions",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "ServerDefinitions",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Secrets",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "PendingRegistrations",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Games",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "DeploymentTargets",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "AspNetUsers",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "AspNetRoles",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Artifacts",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AlterColumn<Guid>(
                name: "Id",
                table: "Agents",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldDefaultValueSql: "uuidv7()");

            migrationBuilder.AddForeignKey(
                name: "FK_ServerOperations_AspNetUsers_RequestedByUserId",
                table: "ServerOperations",
                column: "RequestedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
