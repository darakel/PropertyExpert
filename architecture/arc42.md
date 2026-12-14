# Architektur des Damage Assessment Intake Service

## Ziele und Randbedingungen

Mandantentrennung, verbindliche Auftragsänderungen und nachvollziehbare Zustellung bei mehreren Instanzen. .NET 11 und PostgreSQL laufen lokal über Compose. Automatisierte Tests verwenden PostgreSQL.

## Laufzeit und Bausteine

ASP.NET Core nimmt Anfragen entgegen und greift mit Dapper auf PostgreSQL zu. Der einmalige DbUp-Startschritt bereitet das Schema vor. Ein getrennt skalierbarer Worker übernimmt Outbox und Rebus aus demselben Image wie die API.

Der Auftrag heißt im Fachmodell AssessmentRequest. Das Modul AssessmentRequests gliedert sich in HTTP-Endpunkte, Anwendungslogik, Fachregeln und PostgreSQL-Zugriff. Zustellung und Migrationen liegen in eigenen Bereichen.

## Laufzeitsichten

Die [Ablaufdiagramme](flows.md) zeigen Anlage, Bearbeitung, Zustellung und Pagination. Der [grafische A/C-Vergleich](workflow-a-c.svg) zeigt die implementierte Variante und die asynchrone Ausbauoption.

## Entscheidungen

- [Migrationen vor dem API-Start](decisions/001-migrations.md)
- [SQL-Datenzugriff mit Dapper](decisions/002-data-access.md)
- [Auftragsänderungen synchron festschreiben](decisions/003-synchronous-mutations.md)
- [Transaktionale Outbox mit Rebus](decisions/004-outbox-and-transport.md)
- [Stabile Pagination bei parallelen Anlagen](decisions/005-pagination.md)
- [Auftragsmodul nach Verantwortlichkeit gliedern](decisions/006-assessment-request-structure.md)
