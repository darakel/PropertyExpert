CREATE TABLE assessment.countries (
    code text PRIMARY KEY,
    currency text NOT NULL,
    expert_threshold numeric NOT NULL CHECK (expert_threshold > 0)
);

CREATE TABLE assessment.corporations (
    id uuid PRIMARY KEY,
    name text NOT NULL,
    api_key text NOT NULL UNIQUE,
    webhook_url text,
    always_expert text[] NOT NULL DEFAULT '{}'
);

CREATE TABLE assessment.corporation_countries (
    corporation_id uuid REFERENCES assessment.corporations,
    country_code text REFERENCES assessment.countries,
    expert_threshold numeric CHECK (expert_threshold > 0),
    PRIMARY KEY (corporation_id, country_code)
);