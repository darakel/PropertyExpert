# Entwicklungsleitlinien

## Anforderungen und Architektur

- Kläre offene fachliche Entscheidungen vor der Implementierung. Maßgeblich sind die Aufgabenstellung und die dokumentierten API-Verträge.
- Prüfe bei Architekturänderungen die vorhandenen ADRs. Dokumentiere Alternativen, Entscheidung und beobachtbare Auswirkungen in einem neuen ADR und verlinke ihn in arc42.
- Halte HTTP-Vertrag, Fachregeln und PostgreSQL-Zugriff innerhalb von AssessmentRequests getrennt. Fachregeln sollen unabhängig von ASP.NET Core prüfbar sein.

## Datenkonsistenz

- Binde jeden Auftragszugriff an die Mandanten-ID. Sichere Idempotenz und Versionsprüfung in PostgreSQL ab.
- Persistiere Auftrag, Audit und gegebenenfalls das Outbox-Ereignis atomar. Führe externe HTTP-Aufrufe außerhalb der Auftragstransaktion aus.
- Verwende versionierte Migrationen. API und Worker starten nach erfolgreicher Migration. Behandle Demo-Seeds als wiederholbare Initialisierung.

## Umsetzung und Prüfung

- Schneide Commits nach einem Verhalten, einer Architekturentscheidung oder einem überprüfbaren Infrastrukturbaustein. Ziel sind möglichst weniger als 100 geänderte handgeschriebene Codezeilen pro Commit.
- Sichere Fachregeln mit NUnit und Datenbankgarantien mit PostgreSQL-Integrationstests ab. Steuere Zeit und konkurrierende Transaktionen in Tests gezielt.
- Prüfe Änderungen auf Vertragskompatibilität, Datenkonsistenz und Verständlichkeit. Dokumentiere Messbedingungen und verbleibende Grenzen bei Performance- oder Betriebsnachweisen.