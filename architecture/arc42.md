# Architektur des Damage Assessment Intake Service

## Ziele und Randbedingungen

Mandantentrennung, verbindliche Auftragsänderungen und nachvollziehbare Zustellung bei mehreren Instanzen. .NET 11 und PostgreSQL laufen lokal über Compose. Automatisierte Tests verwenden PostgreSQL.

## Laufzeit und Bausteine

ASP.NET Core nimmt Anfragen entgegen und greift mit Dapper auf PostgreSQL zu. Der einmalige DbUp-Startschritt bereitet das Schema vor. Ein getrennt skalierbarer Worker übernimmt Outbox und Rebus aus demselben Image wie die API.

## Entscheidungen

- [Migrationen vor dem API-Start](decisions/001-migrations.md)
- [SQL-Datenzugriff mit Dapper](decisions/002-data-access.md)
- [Auftragsänderungen synchron festschreiben](decisions/003-synchronous-mutations.md)
- [Transaktionale Outbox mit Rebus](decisions/004-outbox-and-transport.md)
- [Stabile Pagination bei parallelen Anlagen](decisions/005-pagination.md)