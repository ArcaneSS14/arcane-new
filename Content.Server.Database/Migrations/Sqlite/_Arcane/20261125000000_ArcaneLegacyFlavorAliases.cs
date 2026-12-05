// Arcane-Start
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Content.Server.Database.Migrations.Sqlite;

[DbContext(typeof(SqliteServerDbContext))]
[Migration("20261125000000_ArcaneLegacyFlavorAliases")]
public sealed class ArcaneLegacyFlavorAliases : Migration
{
    // The cross-build shared database uses PostgreSQL. The EF model is unchanged.
    protected override void Up(MigrationBuilder migrationBuilder) { }
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
// Arcane-End
