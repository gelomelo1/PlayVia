using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmailFirstRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NormalizedDisplayName",
                table: "AspNetUsers",
                type: "character varying(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.Sql("""
                WITH ranked_names AS (
                    SELECT "Id", "DisplayName",
                           row_number() OVER (
                               PARTITION BY upper(btrim("DisplayName"))
                               ORDER BY "CreatedAt", "Id") AS duplicate_rank
                    FROM "AspNetUsers"
                ),
                proposed_names AS (
                    SELECT "Id",
                           CASE
                               WHEN btrim("DisplayName") = ''
                                   THEN 'User-' || "Id"::text
                               WHEN duplicate_rank > 1
                                   THEN left(btrim("DisplayName"), 122) || '-' || "Id"::text
                               ELSE btrim("DisplayName")
                           END AS proposed_name,
                           duplicate_rank
                    FROM ranked_names
                ),
                conflicting_names AS (
                    SELECT proposed_name
                    FROM proposed_names
                    GROUP BY proposed_name
                    HAVING count(*) > 1
                )
                UPDATE "AspNetUsers" AS users
                SET "DisplayName" = CASE
                    WHEN btrim(ranked_names."DisplayName") = ''
                        THEN 'User-' || users."Id"::text
                    WHEN ranked_names.duplicate_rank > 1
                         OR proposed_names.proposed_name IN (
                             SELECT proposed_name FROM conflicting_names)
                        THEN left(btrim(ranked_names."DisplayName"), 122) || '-' || users."Id"::text
                    ELSE btrim(ranked_names."DisplayName")
                END
                FROM ranked_names
                JOIN proposed_names USING ("Id")
                WHERE users."Id" = ranked_names."Id";

                UPDATE "AspNetUsers"
                SET "NormalizedDisplayName" = upper("DisplayName");

                UPDATE "AspNetUsers"
                SET "Email" = 'legacy-' || replace("Id"::text, '-', '') || '@invalid.playvia',
                    "NormalizedEmail" = upper('legacy-' || replace("Id"::text, '-', '') || '@invalid.playvia'),
                    "UserName" = 'legacy-' || replace("Id"::text, '-', '') || '@invalid.playvia',
                    "NormalizedUserName" = upper('legacy-' || replace("Id"::text, '-', '') || '@invalid.playvia')
                WHERE "EmailConfirmed" = false;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "NormalizedDisplayName",
                table: "AspNetUsers",
                type: "character varying(160)",
                maxLength: 160,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(160)",
                oldMaxLength: 160,
                oldNullable: true);

            migrationBuilder.CreateTable(
                name: "PendingRegistrations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerificationTokenHash = table.Column<byte[]>(type: "bytea", nullable: false),
                    ProtectedVerificationToken = table.Column<string>(type: "text", nullable: false),
                    VerificationTokenExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastVerificationEmailAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerificationEmailCount = table.Column<int>(type: "integer", nullable: false),
                    EmailCountWindowStartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TokenVersion = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingRegistrations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "DisplayNameIndex",
                table: "AspNetUsers",
                column: "NormalizedDisplayName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PendingRegistrations_CreatedAt",
                table: "PendingRegistrations",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PendingRegistrations_NormalizedEmail",
                table: "PendingRegistrations",
                column: "NormalizedEmail",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PendingRegistrations");

            migrationBuilder.DropIndex(
                name: "DisplayNameIndex",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NormalizedDisplayName",
                table: "AspNetUsers");
        }
    }
}
