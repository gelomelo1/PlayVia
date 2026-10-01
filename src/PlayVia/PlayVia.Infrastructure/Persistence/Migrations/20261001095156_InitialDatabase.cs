using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PlayVia.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlayViaDbContext))]
[Migration("20261001095156_InitialDatabase")]
public sealed class InitialDatabase : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // EF creates its migration history table; business tables come with their features.
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        modelBuilder
            .HasAnnotation("ProductVersion", "10.0.12")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        modelBuilder.UseIdentityByDefaultColumns();
    }
}
