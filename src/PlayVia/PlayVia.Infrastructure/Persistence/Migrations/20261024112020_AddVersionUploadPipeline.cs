using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionUploadPipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ServerDefinitionVersions.ArtifactId referenced a single package-level
            // artifact. Artifacts are now per-file content records referenced through
            // ServerDefinitionVersionFiles, so the old column is dropped. Versions that
            // only had the legacy reference (the development placeholder) have no files
            // and are recreated through the upload pipeline by the development seeder.
            migrationBuilder.DropForeignKey(
                name: "FK_ServerDefinitionVersions_Artifacts_ArtifactId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropIndex(
                name: "IX_ServerDefinitionVersions_ArtifactId",
                table: "ServerDefinitionVersions");

            migrationBuilder.DropColumn(
                name: "ArtifactId",
                table: "ServerDefinitionVersions");

            migrationBuilder.CreateTable(
                name: "ServerDefinitionVersionFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    ServerDefinitionVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArtifactId = table.Column<Guid>(type: "uuid", nullable: false),
                    Path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServerDefinitionVersionFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFiles_Artifacts_ArtifactId",
                        column: x => x.ArtifactId,
                        principalTable: "Artifacts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFiles_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFiles_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ServerDefinitionVersionFiles_ServerDefinitionVersions_Serve~",
                        column: x => x.ServerDefinitionVersionId,
                        principalTable: "ServerDefinitionVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VersionUploadOperations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "uuidv7()"),
                    OwnerUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ServerDefinitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ServerDefinitionVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Stage = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    StageCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StatusMessage = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ErrorMessage = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    IssuesJson = table.Column<string>(type: "jsonb", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VersionUploadOperations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VersionUploadOperations_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_VersionUploadOperations_AspNetUsers_OwnerUserId",
                        column: x => x.OwnerUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VersionUploadOperations_AspNetUsers_UpdatedByUserId",
                        column: x => x.UpdatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_VersionUploadOperations_ServerDefinitionVersions_ServerDefi~",
                        column: x => x.ServerDefinitionVersionId,
                        principalTable: "ServerDefinitionVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_VersionUploadOperations_ServerDefinitions_ServerDefinitionId",
                        column: x => x.ServerDefinitionId,
                        principalTable: "ServerDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFiles_ArtifactId",
                table: "ServerDefinitionVersionFiles",
                column: "ArtifactId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFiles_CreatedByUserId",
                table: "ServerDefinitionVersionFiles",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFiles_ServerDefinitionVersionId_Path",
                table: "ServerDefinitionVersionFiles",
                columns: new[] { "ServerDefinitionVersionId", "Path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersionFiles_UpdatedByUserId",
                table: "ServerDefinitionVersionFiles",
                column: "UpdatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_VersionUploadOperations_CreatedByUserId",
                table: "VersionUploadOperations",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_VersionUploadOperations_OwnerUserId_CreatedAt",
                table: "VersionUploadOperations",
                columns: new[] { "OwnerUserId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VersionUploadOperations_ServerDefinitionId",
                table: "VersionUploadOperations",
                column: "ServerDefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_VersionUploadOperations_ServerDefinitionVersionId",
                table: "VersionUploadOperations",
                column: "ServerDefinitionVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_VersionUploadOperations_Status_CreatedAt",
                table: "VersionUploadOperations",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_VersionUploadOperations_UpdatedByUserId",
                table: "VersionUploadOperations",
                column: "UpdatedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServerDefinitionVersionFiles");

            migrationBuilder.DropTable(
                name: "VersionUploadOperations");

            migrationBuilder.AddColumn<Guid>(
                name: "ArtifactId",
                table: "ServerDefinitionVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServerDefinitionVersions_ArtifactId",
                table: "ServerDefinitionVersions",
                column: "ArtifactId");

            migrationBuilder.AddForeignKey(
                name: "FK_ServerDefinitionVersions_Artifacts_ArtifactId",
                table: "ServerDefinitionVersions",
                column: "ArtifactId",
                principalTable: "Artifacts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
