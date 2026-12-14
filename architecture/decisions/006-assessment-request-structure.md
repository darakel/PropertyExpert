# ADR 006 – Auftragsmodul nach Verantwortlichkeit gliedern

## Kontext

Die Dateien für HTTP, Fachregeln und PostgreSQL lagen nebeneinander in Intake. Die Statusregeln waren mit HTTP-Ergebnissen verbunden. Der Name Assessment bezeichnete im Code einen Assessment Request.

## Optionen

| Option | Vorteil | Nachteil |
| --- | --- | --- |
| Ein Projekt mit Fachmodul und Unterordnern | Klare Einstiegspunkte bei weiterhin einem Build und Image. | Projektgrenzen erzwingen die Abhängigkeiten zwischen den Ordnern nicht. |
| Ordner je Anwendungsfall | Pro Anwendungsfall liegen zugehörige Schritte beieinander. | Gemeinsame Regeln und SQL-Grenzen werden bei wenigen Endpunkten schwerer auffindbar. |
| API-, Anwendungs- und Infrastrukturprojekte | Projektreferenzen können technische Abhängigkeiten absichern. | Zusätzliche Projekte, Registrierungen und Verträge erhöhen die Einstiegskosten. |

## Entscheidung und Folgen

AssessmentRequests bleibt ein Modul im bestehenden Projekt. Endpoints enthält HTTP-Verträge und Handler. Application enthält abfragebezogene und validierte Eingabeverarbeitung. Domain enthält Auftragszustand, Routing und Statusregeln. Persistence hält die Dapper-Abfragen und Transaktionsgrenzen. Statusregeln geben fachliche Ergebnisse zurück, die der HTTP-Handler übersetzt. AssessmentRequest entspricht dem Begriff des Aufgabenblatts.

Der Build bleibt bei einem Image. HTTP-Routen, Statuscodes, ETag-Verhalten und das PostgreSQL-Schema bleiben durch die vorhandenen Integrationstests abgesichert. Ein späterer asynchroner Handler kann die Fachregeln wiederverwenden. Bei mehreren unabhängigen Einstiegspunkten wird geprüft, ob eigene Projekte die Abhängigkeiten besser durchsetzen.