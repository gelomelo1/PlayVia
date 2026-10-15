using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PersistRegistrationReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CompletedRegistrationId",
                table: "AspNetUsers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "CompletedRegistrationIdIndex",
                table: "AspNetUsers",
                column: "CompletedRegistrationId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "CompletedRegistrationIdIndex",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "CompletedRegistrationId",
                table: "AspNetUsers");
        }
    }
}
