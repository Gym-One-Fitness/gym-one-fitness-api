using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GymOneFitness.Infrastructure.Outbox.Migrations;

/// <inheritdoc />
public partial class DurableOutbox : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("infrastructure");
        migrationBuilder.Sql("""
            CREATE TABLE infrastructure.outbox_events (
                id uuid PRIMARY KEY CHECK (uuid_extract_version(id) IS NOT DISTINCT FROM 7),
                event_type text NOT NULL,
                aggregate_id uuid NOT NULL,
                payload jsonb NOT NULL,
                available_at timestamptz NOT NULL,
                attempts integer NOT NULL DEFAULT 0 CHECK (attempts >= 0),
                locked_by text,
                locked_until timestamptz,
                delivered_at timestamptz,
                exhausted_at timestamptz,
                last_error text CHECK (length(last_error) <= 64),
                created_at timestamptz NOT NULL,
                updated_at timestamptz NOT NULL,
                version bigint NOT NULL DEFAULT 1,
                CONSTRAINT lease_pair CHECK ((locked_by IS NULL) = (locked_until IS NULL)),
                CONSTRAINT one_outcome CHECK (num_nonnulls(delivered_at, exhausted_at, locked_by) <= 1)
            );
            CREATE INDEX ix_outbox_pending ON infrastructure.outbox_events (available_at, id)
                WHERE delivered_at IS NULL AND exhausted_at IS NULL;

            CREATE TABLE infrastructure.processed_events (
                id uuid PRIMARY KEY DEFAULT uuidv7(),
                consumer text NOT NULL,
                event_id uuid NOT NULL REFERENCES infrastructure.outbox_events(id),
                created_at timestamptz NOT NULL DEFAULT now(),
                processed_at timestamptz NOT NULL DEFAULT now(),
                CONSTRAINT uq_processed_consumer_event UNIQUE (consumer, event_id)
            );
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("processed_events", "infrastructure");
        migrationBuilder.DropTable("outbox_events", "infrastructure");
    }
}
