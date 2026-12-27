-- Apply as the provisioning owner in gym_one_fitness after DurableOutbox.
BEGIN;
GRANT USAGE ON SCHEMA infrastructure TO gym_api, gym_worker;
GRANT INSERT (id, event_type, aggregate_id, payload, available_at, created_at, updated_at)
    ON infrastructure.outbox_events TO gym_api;
GRANT SELECT (id, event_type, payload, available_at, attempts, locked_by, locked_until,
              delivered_at, exhausted_at, version),
      UPDATE (available_at, attempts, locked_by, locked_until, delivered_at, exhausted_at,
              last_error, updated_at, version)
    ON infrastructure.outbox_events TO gym_worker;
GRANT SELECT (consumer, event_id), INSERT (consumer, event_id)
    ON infrastructure.processed_events TO gym_worker;
COMMIT;
