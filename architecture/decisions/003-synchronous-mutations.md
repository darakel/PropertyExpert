# ADR 003 – Auftragsänderungen synchron festschreiben

## Entscheidung

Die API speichert die fachliche Änderung, Audit und gegebenenfalls das Outbox-Event atomar. HTTP 200 enthält die bereits wirksame Änderung und den neuen ETag.

| Option | Vorteil | Nachteil |
| --- | --- | --- |
| Synchrone Änderung | Verbindliches Ergebnis mit dem geforderten API-Vertrag. | Bei gleicher Version muss der unterlegene Client neu lesen. Schreiblast wirkt auf die HTTP-Latenz. |
| Dauerhafte Befehlsannahme mit HTTP 202 | Lastspitzen puffern und angenommene Bearbeitung vor Abschluss verarbeiten. | Vorgangsstatus, idempotente Befehle, Abschlusssperre und Fehlerwiederanlauf werden nötig. |

Für die zweite Option kommen eine Vorgangs-ID, Reihenfolge pro Auftrag und ein eigener API-Vertrag hinzu. Offene oder gescheiterte Bearbeitung blockiert dann den Abschluss. Grobe Umbaukostenschätzung ab getesteter synchroner Lösung: drei bis sechs Entwicklertage ohne Clientmigration.