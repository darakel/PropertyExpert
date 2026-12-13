INSERT INTO assessment.countries (code, currency, expert_threshold)
VALUES ('DE', 'EUR', 10000), ('AU', 'AUD', 12000), ('US', 'USD', 15000)
ON CONFLICT DO NOTHING;

INSERT INTO assessment.corporations (id, name, api_key, webhook_url, always_expert)
VALUES
  ('00000000-0000-0000-0000-000000000001', 'A', 'demo-key-a', 'http://receiver:8080/webhooks/a', '{Fire}'),
  ('00000000-0000-0000-0000-000000000002', 'B', 'demo-key-b', 'http://receiver:8080/webhooks/b', '{Fire,Storm}')
ON CONFLICT DO NOTHING;

INSERT INTO assessment.corporation_countries (corporation_id, country_code, expert_threshold)
SELECT company.id, country.code,
       CASE WHEN company.name = 'B' AND country.code = 'DE' THEN 5000 END
FROM assessment.corporations company
CROSS JOIN assessment.countries country
WHERE company.id IN ('00000000-0000-0000-0000-000000000001', '00000000-0000-0000-0000-000000000002')
  AND country.code IN ('DE', 'AU', 'US')
ON CONFLICT DO NOTHING;