# Implementierungsplan

## Ziel und Randbedingungen

Der Damage Assessment Intake Service nimmt Schadenbegutachtungsaufträge mandantenbezogen an, bestimmt ihre Route und verwaltet Dokumente, Status und Historie. Änderungen werden synchron festgeschrieben. Ein separater Worker stellt fachliche Ereignisse über Rebus als Webhooks zu. Die Abgabe umfasst Quellcode, Migrationen, Tests und ein reproduzierbares Compose-Setup.

## Architekturgrundlagen

- ASP.NET Core auf .NET 11 und PostgreSQL. Die API nutzt Dapper und Npgsql. DbUp führt versionierte SQL-Migrationen in einem einmaligen Compose-Dienst aus.
- API, Worker und Demo-Empfänger verwenden dasselbe Image mit getrennten Startmodi. Das Auftragsmodul trennt Endpunkte, Anwendung, Fachregeln und Persistenz.
- Auftrag, Audit und gegebenenfalls Outbox-Ereignis werden in einer Datenbanktransaktion gespeichert. Rebus nutzt PostgreSQL als Transport. Die [Architekturentscheidungen](architecture/arc42.md#entscheidungen) dokumentieren Alternativen und Folgen.

## Arbeitspakete und Abnahme

| Paket | Umfang | Abnahmekriterium |
| --- | --- | --- |
| 1. Laufzeit und Datenbank | API-Grundgerüst, Problem Details, Korrelations-ID, Health, OpenAPI, Compose, Migrationen und Seeds | Eine frische Datenbank wird initialisiert. API und Worker starten nach erfolgreicher Migration. Erneute Migrationen und Seeds sind wiederholbar. |
| 2. Mandant und Routing | API-Key, Eingabeprüfung, länder- und mandantenbezogene Routingregeln | Fehlende oder unbekannte Schlüssel ergeben 401. Routing, Schwellenwerte und Konfigurationsänderungen sind fachlich geprüft. |
| 3. Auftragsanlage | Mandantenbezogener Unique Constraint, normalisierte Originaleingabe, Transaktion mit Audit und Outbox | Parallele identische Anlagen erzeugen genau einen Auftrag und ein Anlageereignis. Eine identische Wiederholung liefert 200 mit dem aktuellen Stand. Abweichende Eingaben ergeben 409. |
| 4. Lebenszyklus und Historie | Zustandsübergänge, Dokumentlimit, ETag und Audit | Konkurrierende Änderungen mit demselben ETag können nur einmal erfolgreich sein. Veraltete Versionen ergeben 412. Dokumente und Historie bleiben mandantenbezogen. |
| 5. Listenabfrage | Filter, Keyset-Cursor und PostgreSQL-Sichtbarkeitsmarke | Gleich sortierte Treffer bleiben eindeutig. Spät committete Anlagen erscheinen in einem neuen Durchlauf. Status- und Routenfilter werden je Seite aktuell ausgewertet. |
| 6. Webhooks | Outbox-Relay, Rebus-Worker, HTTP-Zustellstatus und Error Queue | Zustellversuche verwenden dieselbe Event-ID. Nach 5, 15, 45 und 120 Sekunden sind Wiederholungen fällig. Der fünfte persistierte HTTP-Fehlschlag beendet die Zustellung. Ein langsamer Mandant blockiert andere Mandanten nicht. |
| 7. Freigabe und Nachweise | NUnit, PostgreSQL-Testcontainers, Coverage, Compose-Smoke-Test und Lastmessung | Unit- und Integrationstests sind reproduzierbar. Zwei API-Instanzen nutzen dieselbe Datenbank. Die Demo-Baseline misst 10, 25 und 50 Anfragen pro Sekunde und weist Erfolge und Fehler getrennt aus. |

## Prüfschwerpunkte

- Idempotenz und ETag mit konkurrierenden API-Aufrufen gegen dieselbe PostgreSQL-Datenbank prüfen.
- Fehler beim Schreiben der Outbox erzwingen und den Rollback von Auftrag und Audit verifizieren.
- Einen verspäteten Commit zwischen zwei Cursor-Seiten platzieren und die sichtbare Treffermenge prüfen.
- HTTP-Fehler, persistierte Retry-Termine und technische Rebus-Fehler getrennt prüfen.

Die [Testanleitung](TESTING.md) enthält Startbefehle und erwartete Ergebnisse. Das [README](README.md) dokumentiert den verifizierten Teststand und die gemessene Demo-Baseline. Ein Grenzwert für eine Performance-Wiedervorlage setzt vergleichbare Messläufe voraus.