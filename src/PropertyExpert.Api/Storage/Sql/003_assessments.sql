CREATE TABLE assessment.requests (
    id uuid PRIMARY KEY,
    corporation_id uuid NOT NULL REFERENCES assessment.corporations,
    external_order_id text COLLATE "C" NOT NULL CHECK (length(external_order_id) BETWEEN 1 AND 64),
    country_code text NOT NULL,
    original_submission text NOT NULL,
    status text NOT NULL,
    route text NOT NULL,
    routing_reason text NOT NULL,
    documents text[] NOT NULL CHECK (cardinality(documents) <= 20),
    missing_documents text[] NOT NULL,
    created_at_utc timestamptz NOT NULL,
    updated_at_utc timestamptz NOT NULL,
    created_xid xid8 NOT NULL DEFAULT pg_current_xact_id(),
    version bigint NOT NULL DEFAULT 1,
    UNIQUE (corporation_id, external_order_id)
);

CREATE INDEX requests_recent ON assessment.requests (corporation_id, created_at_utc DESC, id DESC);

CREATE TABLE assessment.audit (
    request_id uuid NOT NULL REFERENCES assessment.requests,
    version bigint NOT NULL,
    occurred_at_utc timestamptz NOT NULL,
    trigger text NOT NULL,
    from_status text,
    to_status text NOT NULL,
    from_route text,
    to_route text NOT NULL,
    PRIMARY KEY (request_id, version)
);

REVOKE UPDATE ON assessment.audit FROM propertyexpert_runtime;

CREATE TABLE assessment.outbox (
    event_id uuid PRIMARY KEY,
    corporation_id uuid NOT NULL REFERENCES assessment.corporations,
    request_id uuid NOT NULL REFERENCES assessment.requests,
    event_type text NOT NULL,
    occurred_at_utc timestamptz NOT NULL,
    status text NOT NULL DEFAULT 'Pending',
    failed_attempts integer NOT NULL DEFAULT 0,
    next_attempt_at timestamptz NOT NULL,
    dispatch_after timestamptz NOT NULL,
    delivery_token uuid,
    delivery_until timestamptz,
    last_error text
);