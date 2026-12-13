CREATE INDEX outbox_ready
    ON assessment.outbox (corporation_id, next_attempt_at, occurred_at_utc, event_id)
    WHERE status = 'Pending';