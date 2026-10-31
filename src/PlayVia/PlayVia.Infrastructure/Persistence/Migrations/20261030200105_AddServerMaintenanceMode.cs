using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PlayVia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddServerMaintenanceMode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "MaintenanceSince",
                table: "ServerInstances",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MaintenanceSince",
                table: "ServerInstances");

            migrationBuilder.UpdateData(
                table: "GameAdapters",
                keyColumn: "Id",
                keyValue: new Guid("019a2a00-0000-7000-8000-000000000001"),
                column: "SupportedGames",
                value: new List<string> { "igdb:121" });
        }
    }
}
