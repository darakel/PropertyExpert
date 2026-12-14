# Damage Assessment Intake Service

Mandantenfähige ASP.NET-Core-API auf .NET 11 und PostgreSQL. Die API schreibt Änderungen synchron. Ein separater Worker liefert Outbox-Ereignisse über Rebus an einen Demo-Webhook. `src/` enthält den Dienst, `tests/` die NUnit-Tests und `architecture/` die Architektur und ADRs.

## Schnellzugriff

- [Ablaufdiagramme und A/C-Vergleich](architecture/flows.md)
- [Testanleitung und ETag-Erklärung](TESTING.md)
- [Implementierungsplan](PLAN.md) und [Entwicklungsleitlinien](AGENTS.md)

## Voraussetzungen und Start

- .NET SDK gemäß `global.json`, Docker mit Compose und für den Lasttest Python 3.
- Im Repository: `docker compose up --build -d`. Compose startet PostgreSQL, Migration und Seed; API und Worker warten auf eine erfolgreiche Migration. Der Receiver protokolliert Demo-Webhooks: `docker compose logs -f receiver worker`.
- [Swagger UI](http://localhost:8080/swagger/index.html) ist im Compose-Setup für die Demo aktiv. Unter **Authorize** `demo-key-a` oder `demo-key-b` eingeben, dann einen Endpunkt mit **Try it out** ausführen. Wenn Windows-Loopback mit Podman nicht erreichbar ist, zeigt der [Testleitfaden](TESTING.md#im-browser-ausprobieren) den lokalen Tunnel.
- `curl.exe http://localhost:8080/health` prüft den API-Prozess; OpenAPI liegt unter `/openapi/v1.json`. `docker compose down` stoppt die Dienste; `docker compose down -v` löscht zusätzlich die Demo-Datenbank.
- `dotnet test` baut und prüft die Lösung. Die Integrationstests benötigen einen erreichbaren Docker-Daemon und verwenden PostgreSQL-Testcontainer.

Die Demo-Schlüssel `demo-key-a` und `demo-key-b` gehören zu getrennten Mandanten. Beispiel in PowerShell:

```powershell
$body = @{ externalOrderId = 'demo-1'; countryCode = 'DE'; currency = 'EUR'; estimatedDamageAmount = 100; damageType = 'Water'; incidentDate = [DateTime]::UtcNow.ToString('yyyy-MM-dd'); documents = @('DamagePhoto','Invoice') } | ConvertTo-Json
$created = Invoke-WebRequest http://localhost:8080/api/assessment-requests -Method Post -Headers @{'X-Api-Key'='demo-key-a'} -ContentType 'application/json' -Body $body
$created.Content
$created.Headers.Location
$created.Headers.ETag
```

`GET` auf die Location liefert den Auftrag, `GET .../{id}/history` seine Historie. Eine identische Wiederholung liefert 200 statt 201 und den aktuellen ETag; eine abweichende Wiederholung mit derselben externen ID liefert 409. `POST .../{id}/transitions` mit `{"action":"Start"}`, `Complete` oder `Cancel` und `If-Match` ändert den Status. `POST .../{id}/documents` mit `{"documents":["DamagePhoto","Invoice"]}` ergänzt Dokumente. Für Änderungen den zuletzt gelieferten ETag verwenden.

## Wo liegen die Endpunkte?

[Program.cs](src/PropertyExpert.Api/Program.cs) konfiguriert die Anwendung und ruft `MapAssessments()` auf. Die HTTP-Routen stehen in [AssessmentEndpoints.cs](src/PropertyExpert.Api/AssessmentRequests/Endpoints/AssessmentEndpoints.cs). Das sind ASP.NET Core Minimal APIs. Die Handler für Dokumente und Statuswechsel stehen in [MutationEndpoints.cs](src/PropertyExpert.Api/AssessmentRequests/Endpoints/MutationEndpoints.cs), der Listen-Handler in [ListEndpoint.cs](src/PropertyExpert.Api/AssessmentRequests/Endpoints/ListEndpoint.cs).

Im Modul `AssessmentRequests/` liegen HTTP-Verträge und Handler unter `Endpoints/`. `Application/` enthält Eingabeprüfung und Abfragewerte. `Domain/` enthält den Auftrag, Routing und Statusregeln. In `Persistence/` stehen Mandantenauflösung, Dapper-Abfragen und PostgreSQL-Transaktionen. `Storage/` enthält Migrationen und Seeds. `Notifications/` enthält Outbox-Relay, Rebus-Worker und Demo-Empfänger.

## Verhalten und Grenzen

- Routing prüft in dieser Reihenfolge Notfall, inklusiven Betragsschwellenwert, mandantenspezifische Expertentypen und Pflichtdokumente. Ergebnis ist `ExpertReview`, `AutomaticReview` oder `ManualReview`; letzteres beginnt in `AwaitingDocuments`, die anderen in `Open`. Ein Foto und eine Rechnung oder ein Kostenvoranschlag erfüllen die Dokumentpflicht. Nach Vervollständigung wechselt `AwaitingDocuments` zu `Open` und `AutomaticReview`.
- Routinggründe sind `Emergency`, `DamagesAtOrAboveThreshold`, `DamageTypeRequiresExpert`, `RequiredDocumentsPresent`, `RequiredDocumentsMissing` und `DocumentsCompleted`.
- Audit-Trigger sind `RequestCreated`, `Start`, `Complete`, `Cancel` und `AddDocuments`. Auftrag, Audit und gegebenenfalls Event werden atomar gespeichert. Dokumentzugänge ohne Statuswechsel erzeugen kein fachliches Event.
- Listen verwenden einen an Mandant und Filter gebundenen Cursor mit Sichtbarkeitsmarke; neue Anlagen erscheinen erst in einem neuen Durchlauf. Veränderliche Filter werden pro Seite aktuell ausgewertet. `cursorTtlMinutes` gilt nur auf Seite 1, Standard 30, Bereich 1–120.
- Fehler verwenden Problem Details mit `code` und Korrelations-ID: `invalid_api_key` (401), `assessment_not_found` (404), `invalid_request`/`invalid_filter`/`invalid_cursor`/`cursor_expired` (400), `external_order_conflict`/`invalid_status` (409), `etag_mismatch` (412) und `if_match_required` (428). Fehlerhafte Änderungen werden nicht übernommen.
- Nach einem HTTP-Fehlschlag folgen bis zu vier Wiederholungen nach 5, 15, 45 und 120 Sekunden; nach fünf persistierten Fehlschlägen ist die Zustellung fehlgeschlagen. Transportfehler sind getrennt zu betrachten. Zustellung ist mindestens einmal möglich und kann ungeordnet erfolgen; Empfänger sollten anhand der stabilen Event-ID deduplizieren. Ein Absturz nach Verarbeitung beim Empfänger und vor lokalem Speichern kann einen zusätzlichen externen Aufruf auslösen.
- Eine fehlgeschlagene Migration verhindert den Start von API und Worker. Ein API-Rollback setzt ein kompatibles Schema voraus; destruktive Migrationen brauchen einen Wiederherstellungsplan. DbUp migriert das Anwendungsschema. Der PostgreSQL-Transport von Rebus initialisiert seine Tabelle im eigenen Messaging-Schema. SQL und Transaktionsgrenzen sind mit Dapper explizit, dadurch bleibt mehr Datenzugriffs- und Outbox-Code selbst zu warten. Eine asynchrone Befehlsannahme mit 202 wäre ein anderer Vertrag (ADR 003). RabbitMQ ist bei nachgewiesenem Transportengpass eine spätere Option.

## Error Queue und Wiederanlauf

Nach einem technischen Rebus-Fehler bleibt die Nachricht in der Queue `assessment-webhooks-error`. Die Rebus-Nachrichten-ID entspricht der Event-ID. Die Outbox markiert ein offenes, aktuell nicht beanspruchtes Event als `TransportFailed`. Das verbraucht keinen HTTP-Versuch. Nach der Diagnose können Betreiber das Event mit derselben ID wieder freigeben, indem sie seinen Status auf `Pending` und `dispatch_after` sowie `next_attempt_at` auf die aktuelle UTC-Zeit setzen. Die Error-Queue bleibt als Diagnosequelle erhalten. HTTP-`Failed` ist der getrennte fachliche Endzustand nach fünf gespeicherten Fehlschlägen.

## Sicherheit und Betrieb

Compose-Zugangsdaten, API-Keys, Cursor-Signaturschlüssel und Receiver sind ausschließlich für die lokale Demo. Für einen produktiven Einsatz Secrets extern verwalten und rotieren, TLS und vertrauenswürdige Webhook-Ziele sicherstellen, Zugriff beschränken, Logs und Zustellrückstand überwachen und Backup/Wiederherstellung testen. Die Anwendungsrolle ist von der Migrationsrolle getrennt. API-Keys gehören nicht in Logs. Die Demo ersetzt keine Produktionshärtung.

## Testabdeckung

`dotnet test --settings coverage.runsettings --collect:"XPlat Code Coverage"` erzeugt einen Cobertura-Bericht für den handgeschriebenen Anwendungscode. Der verifizierte Podman-Lauf umfasst **47 bestandene Tests**, **90,0 % Zeilenabdeckung** und **83,1 % Zweigabdeckung**. Generierte OpenAPI-Dateien liegen außerhalb der Messung. Die Tests kombinieren isolierte Unit-Tests mit HTTP- und PostgreSQL-Integrationstests. Für Parallelität, Transaktionen und Rebus zählen die fachlichen Assertions mehr als der Prozentwert. Getestet sind unter anderem parallele Anlage und ETag-Updates, ein erzwungener Outbox-Rollback, verspätete Commits, Retry-Termine und die Error Queue. Ein Broker-Wechsel und ein Rollback auf eine ältere Release-Version wurden nicht ausgeführt.

## Reproduzierbare Lastmessung

Zwei getrennt erreichbare API-Instanzen müssen dieselbe Datenbank nutzen. `docker compose --profile load up -d --build api api-secondary worker receiver` startet die zweite Instanz auf Port 8081. `python tools/load_probe.py --origins http://localhost:8080 http://localhost:8081` sendet über jeweils 30 Sekunden insgesamt 10, 25 und 50 Anfragen/s, je zur Hälfte Listen-GET und POST mit neuen Bestell-IDs. Beide Endpunkte werden über beide Ursprünge verteilt. Die Ausgabe enthält erfolgreiche p95 (Nearest Rank) je Endpunkt, 409-Konflikte, HTTP-Fehler, Timeouts und Netzwerkfehler getrennt sowie Plattform und Laufparameter. Der Lauf wärmt beide API-Instanzen vorab mit GET und POST auf. Die Messung erzeugt dauerhafte Demo-Aufträge und Webhook-Verkehr. `--seconds` und `--timeout` ändern Laufzeit und Timeout; die tatsächlich erreichte Planungsdauer mitprüfen. Für vergleichbare Läufe Hardware, Last, Datenbankzustand und Ausgabe festhalten. Es ist keine Produktionskapazitätszusage; ein numerischer Wiedervorlage-Schwellenwert setzt eine gemessene Baseline voraus.

### Gemessene Demo-Baseline

Aufgewärmter Podman-/WSL2-Lauf mit zwei API-Instanzen, einer gemeinsamen PostgreSQL-Datenbank und aktivem Worker. Je Stufe wurden zehn Sekunden lang 50 % Listen-GETs und 50 % neue Anfragen gesendet.

| Anfragen/s | GET p95 | POST p95 | Erfolgreich |
| ---: | ---: | ---: | ---: |
| 10 | 256,8 ms | 289,3 ms | 100 |
| 25 | 857,0 ms | 1147,0 ms | 250 |
| 50 | 376,6 ms | 820,4 ms | 500 |

Alle 850 Anfragen waren erfolgreich. Beide API-Instanzen lieferten einen erfolgreichen Healthcheck, der Migrationsdienst lief erneut durch und der Demo-Webhook wurde als Delivered gespeichert. Die p95-Werte schwankten zwischen den Laststufen. Ein belastbarer Schwellenwert für die ADR-Wiedervorlage braucht wiederholte Läufe unter denselben Bedingungen.

## AI-Zusammenarbeit

GPT-6.1-Terra unterstützte Betriebsdokumentation und Testwerkzeuge, GPT-6.2-Sol prüfte die kritischen Pfade. Ein korrigierter Befund war die fehlende externe Bestell-ID in der 409-Fehlerantwort. Ein weiteres korrigiertes Missverständnis betraf eine frühe Antwort zur JSON-Validierung: Gefragt war die Existenzprüfung für Mandant und externe Bestell-ID. Die Korrektur führte zum Index-Lookup und zum Unique Constraint als Entscheidung bei konkurrierenden Anlagen. Tests prüfen fachliche Risiken und Datenbankverhalten gegen PostgreSQL.

## Podman-Test unter Windows

Eine gestartete Podman-Maschine und das lokal vorhandene Image `mcr.microsoft.com/dotnet/sdk:11.0` vorausgesetzt: `./tools/test-podman.ps1`. Das Skript ermittelt den VM-Socket, bindet ihn für Testcontainers ein und kopiert den Quelltext für den Testlauf in das temporäre Dateisystem des SDK-Containers. Die Testergebnisse werden unter `TestResults/` abgelegt. Das benannte Volume `propertyexpert-nuget` speichert den Paketcache.

Wenn Windows-Loopback zur Podman-VM nicht erreichbar ist, kann der Lasttest aus einem Python-Container im Compose-Netzwerk mit den Ursprüngen `http://api:8080` und `http://api-secondary:8080` laufen.
