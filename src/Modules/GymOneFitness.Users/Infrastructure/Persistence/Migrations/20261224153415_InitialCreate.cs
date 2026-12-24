using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GymOneFitness.Users.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
internal partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "users");

        migrationBuilder.CreateTable(
            name: "users",
            schema: "users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                issuer = table.Column<string>(type: "text", nullable: false),
                subject = table.Column<string>(type: "text", nullable: false),
                status = table.Column<string>(type: "text", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
                table.CheckConstraint("ck_users_issuer_not_blank", "char_length(btrim(issuer)) > 0");
                table.CheckConstraint("ck_users_status", "status IN ('active', 'suspended')");
                table.CheckConstraint("ck_users_subject_not_blank", "char_length(btrim(subject)) > 0");
                table.CheckConstraint("ck_users_version_positive", "version >= 1");
            });

        migrationBuilder.CreateIndex(
            name: "uq_users_issuer_subject",
            schema: "users",
            table: "users",
            columns: new[] { "issuer", "subject" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "users",
            schema: "users");
    }
}
