# ADR 005 – Stabile Pagination bei parallelen Anlagen

## Entscheidung

Ein Keyset-Cursor enthält die Position nach Erstellzeit und ID sowie die PostgreSQL-Sichtbarkeitsmarke der ersten Seite. Der Cursor ist an Mandant und Filter gebunden. Ein GET ohne Cursor lädt einen neuen Durchlauf.

| Option | Vorteil | Nachteil |
| --- | --- | --- |
| Keyset allein | Geringer Aufwand und kurze Cursor. | Späte Commits können während des Durchlaufs sichtbar werden. |
| Keyset plus Sichtbarkeitsmarke | Neuanlagen verändern den laufenden Durchlauf nicht. | PostgreSQL-spezifisch und Cursor-Größe kann mit offenen Transaktionen wachsen. |
| Trefferliste speichern | Auch veränderliche Filter können eingefroren werden. | Schreibaufwand und Speicherbedarf pro Liste. |

Status und Route werden pro Seite aktuell ausgewertet. Das optionale cursorTtlMinutes gilt nur beim ersten Aufruf, mit Standard 30 und Bereich 1–120. Wiedervorlage bei einem messbaren Engpass oder einem fachlichen Bedarf an eingefrorenen Statusfiltern.