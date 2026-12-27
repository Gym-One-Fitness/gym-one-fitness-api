using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace GymOneFitness.IdentityServer.Data.Migrations.Operational;

/// <inheritdoc />
public partial class InitialOperational : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema(
            name: "operational");

        migrationBuilder.CreateTable(
            name: "DeviceCodes",
            schema: "operational",
            columns: table => new
            {
                UserCode = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                DeviceCode = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                SubjectId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                SessionId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                ClientId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                CreationTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Expiration = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Data = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DeviceCodes", x => x.UserCode);
            });

        migrationBuilder.CreateTable(
            name: "Keys",
            schema: "operational",
            columns: table => new
            {
                Id = table.Column<string>(type: "text", nullable: false),
                Version = table.Column<int>(type: "integer", nullable: false),
                Created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Use = table.Column<string>(type: "text", nullable: true),
                Algorithm = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                IsX509Certificate = table.Column<bool>(type: "boolean", nullable: false),
                DataProtected = table.Column<bool>(type: "boolean", nullable: false),
                Data = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Keys", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PersistedGrants",
            schema: "operational",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                Type = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                SubjectId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                SessionId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                ClientId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                CreationTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Expiration = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                ConsumedTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Data = table.Column<string>(type: "character varying(50000)", maxLength: 50000, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PersistedGrants", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "PushedAuthorizationRequests",
            schema: "operational",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ReferenceValueHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Parameters = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PushedAuthorizationRequests", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SamlLogoutSessions",
            schema: "operational",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                LogoutId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                SerializedSession = table.Column<string>(type: "text", nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Version = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SamlLogoutSessions", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SamlSigninStates",
            schema: "operational",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                StateId = table.Column<Guid>(type: "uuid", nullable: false),
                SerializedState = table.Column<string>(type: "text", nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ServiceProviderEntityId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SamlSigninStates", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "ServerSideSessions",
            schema: "operational",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                Key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                Scheme = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                SubjectId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                SessionId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                DisplayName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                Created = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Renewed = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Expires = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                Data = table.Column<string>(type: "text", nullable: false),
                Version = table.Column<int>(type: "integer", nullable: false, defaultValue: 1)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ServerSideSessions", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "SamlLogoutSessionRequestIndices",
            schema: "operational",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                RequestId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                SamlLogoutSessionId = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SamlLogoutSessionRequestIndices", x => x.Id);
                table.ForeignKey(
                    name: "FK_SamlLogoutSessionRequestIndices_SamlLogoutSessions_SamlLogo~",
                    column: x => x.SamlLogoutSessionId,
                    principalSchema: "operational",
                    principalTable: "SamlLogoutSessions",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DeviceCodes_DeviceCode",
            schema: "operational",
            table: "DeviceCodes",
            column: "DeviceCode",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DeviceCodes_Expiration",
            schema: "operational",
            table: "DeviceCodes",
            column: "Expiration");

        migrationBuilder.CreateIndex(
            name: "IX_Keys_Use",
            schema: "operational",
            table: "Keys",
            column: "Use");

        migrationBuilder.CreateIndex(
            name: "IX_PersistedGrants_ConsumedTime",
            schema: "operational",
            table: "PersistedGrants",
            column: "ConsumedTime");

        migrationBuilder.CreateIndex(
            name: "IX_PersistedGrants_Expiration",
            schema: "operational",
            table: "PersistedGrants",
            column: "Expiration");

        migrationBuilder.CreateIndex(
            name: "IX_PersistedGrants_Key",
            schema: "operational",
            table: "PersistedGrants",
            column: "Key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PersistedGrants_SubjectId_ClientId_Type",
            schema: "operational",
            table: "PersistedGrants",
            columns: new[] { "SubjectId", "ClientId", "Type" });

        migrationBuilder.CreateIndex(
            name: "IX_PersistedGrants_SubjectId_SessionId_Type",
            schema: "operational",
            table: "PersistedGrants",
            columns: new[] { "SubjectId", "SessionId", "Type" });

        migrationBuilder.CreateIndex(
            name: "IX_PushedAuthorizationRequests_ExpiresAtUtc",
            schema: "operational",
            table: "PushedAuthorizationRequests",
            column: "ExpiresAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_PushedAuthorizationRequests_ReferenceValueHash",
            schema: "operational",
            table: "PushedAuthorizationRequests",
            column: "ReferenceValueHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SamlLogoutSessionRequestIndices_RequestId",
            schema: "operational",
            table: "SamlLogoutSessionRequestIndices",
            column: "RequestId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SamlLogoutSessionRequestIndices_SamlLogoutSessionId",
            schema: "operational",
            table: "SamlLogoutSessionRequestIndices",
            column: "SamlLogoutSessionId");

        migrationBuilder.CreateIndex(
            name: "IX_SamlLogoutSessions_ExpiresAtUtc",
            schema: "operational",
            table: "SamlLogoutSessions",
            column: "ExpiresAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_SamlLogoutSessions_LogoutId",
            schema: "operational",
            table: "SamlLogoutSessions",
            column: "LogoutId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SamlSigninStates_ExpiresAtUtc",
            schema: "operational",
            table: "SamlSigninStates",
            column: "ExpiresAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_SamlSigninStates_StateId",
            schema: "operational",
            table: "SamlSigninStates",
            column: "StateId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ServerSideSessions_DisplayName",
            schema: "operational",
            table: "ServerSideSessions",
            column: "DisplayName");

        migrationBuilder.CreateIndex(
            name: "IX_ServerSideSessions_Expires",
            schema: "operational",
            table: "ServerSideSessions",
            column: "Expires");

        migrationBuilder.CreateIndex(
            name: "IX_ServerSideSessions_Key",
            schema: "operational",
            table: "ServerSideSessions",
            column: "Key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ServerSideSessions_SessionId",
            schema: "operational",
            table: "ServerSideSessions",
            column: "SessionId");

        migrationBuilder.CreateIndex(
            name: "IX_ServerSideSessions_SubjectId",
            schema: "operational",
            table: "ServerSideSessions",
            column: "SubjectId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DeviceCodes",
            schema: "operational");

        migrationBuilder.DropTable(
            name: "Keys",
            schema: "operational");

        migrationBuilder.DropTable(
            name: "PersistedGrants",
            schema: "operational");

        migrationBuilder.DropTable(
            name: "PushedAuthorizationRequests",
            schema: "operational");

        migrationBuilder.DropTable(
            name: "SamlLogoutSessionRequestIndices",
            schema: "operational");

        migrationBuilder.DropTable(
            name: "SamlSigninStates",
            schema: "operational");

        migrationBuilder.DropTable(
            name: "ServerSideSessions",
            schema: "operational");

        migrationBuilder.DropTable(
            name: "SamlLogoutSessions",
            schema: "operational");
    }
}
