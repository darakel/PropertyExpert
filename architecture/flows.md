# Ablaufdiagramme

## Auftragsanlage und Idempotenz

```mermaid
flowchart TD
    Start["Versicherer sendet POST"] --> Auth{"API-Key gültig?"}
    Auth -->|Nein| Unauth["401"]
    Auth -->|Ja| Validate{"Eingabe für Mandant gültig?"}
    Validate -->|Nein| Invalid["400 mit Feldfehlern"]
    Validate -->|Ja| Lookup{"Auftrag unter Mandant und externer ID vorhanden?"}
    Lookup -->|Ja| Equal
    Lookup -->|Nein| Insert{"Insert gewinnt Unique Constraint?"}
    Insert -->|Nein| Equal{"Ursprüngliche Eingabe gleichwertig?"}
    Equal -->|Ja| Replay["200 mit aktuellem Auftrag und ETag"]
    Equal -->|Nein| Conflict["409 mit externalOrderId"]
    Insert -->|Ja| Commit["Auftrag, Audit und Outbox gemeinsam committen"]
    Commit --> Created["201 mit Location und ETag"]
```

## Änderungen und Abschluss · A und C

[Vergleich als SVG öffnen](workflow-a-c.svg)

```mermaid
flowchart LR
    subgraph A["A · Implementierter Ablauf"]
        direction TB
        A1["Bearbeitung mit If-Match prüfen"] --> A2["Änderung und Audit speichern"]
        A2 --> A3["200 · Änderung ist wirksam"]
        A2 --> A4["Bei Statuswechsel Rebus-Webhook nach Commit"]
        A1 -->|Version veraltet| A5["412 · Auftrag erneut lesen"]
    end
    subgraph C["C · Asynchrone Ausbauoption"]
        direction TB
        C1["Bearbeitung mit Idempotenzschlüssel prüfen"] --> C2["Befehl mit Reihenfolge dauerhaft annehmen"]
        C2 --> C3["202 · Vorgangs-ID"]
        C2 --> C4["Rebus stößt die Bearbeitung an"]
        C4 --> C5{"Frühere angenommene Befehle erfolgreich?"}
        C5 -->|Ja| C6["Vorgemerkten Abschluss speichern"]
        C5 -->|Offen oder gescheitert| C7["Abschluss wartet auf Verarbeitung oder Klärung"]
    end
```

In A erhält jeder erfolgreiche Änderungsaufruf den neuen ETag. Gleichzeitige Änderungen derselben Version können nur einmal erfolgreich sein. Eine Änderung an einem schon abgeschlossenen Auftrag mit aktuellem ETag ergibt `409`. In C würde die Reihenfolge der dauerhaft angenommenen Befehle gelten. Details und Umbauaufwand stehen im [ADR 003](decisions/003-synchronous-mutations.md).

## Webhook, Retry und Error Queue

```mermaid
flowchart TD
    Commit["Fachlicher Commit speichert Event"] --> Relay["Worker übergibt Event-ID an Rebus"]
    Relay --> Queue["Rebus verarbeitet die Nachricht"]
    Queue --> Handler["Worker beansprucht Zustellung pro Mandant"]
    Queue -->|Technisch dauerhaft gescheitert| DLQ["Rebus Error Queue und TransportFailed"]
    Handler --> HasUrl{"Webhook-URL vorhanden?"}
    HasUrl -->|Nein| NotApplicable["NotApplicable"]
    HasUrl -->|Ja| HTTP["HTTP POST mit stabiler Event-ID"]
    HTTP -->|2xx| Delivered["Delivered"]
    HTTP -->|Fehler oder Timeout| Count{"Fünf Fehlschläge gespeichert?"}
    Count -->|Ja| Failed["Failed bleibt gespeichert"]
    Count -->|Nein| Retry["Termin speichern · 5, 15, 45, 120 Sekunden"]
    Retry --> Relay
```

Die Zustellung ändert den bereits gespeicherten Auftrag nicht. Die [Testanleitung](../TESTING.md) zeigt den Ablauf von Anlage bis Zustellung.

## Pagination bei einem verspäteten Commit

```mermaid
sequenceDiagram
    participant Client as Versicherer
    participant API as API
    participant DB as PostgreSQL
    Client->>API: GET ohne Cursor
    API->>DB: Seite 1 und Sichtbarkeitsmarke lesen
    DB-->>API: Treffer und Sichtbarkeitsmarke
    API-->>Client: Treffer und Cursor
    Note over DB: Eine zuvor offene Anlage committet
    Client->>API: GET mit Cursor
    API->>DB: Hinter letzter Position und innerhalb der Sichtbarkeitsmarke lesen
    DB-->>API: Spät committierte Anlage bleibt ausgeschlossen
    API-->>Client: Nächste Seite ohne Lücke durch Neuanlage
    Client->>API: Neuer GET ohne Cursor
    API-->>Client: Neuer Durchlauf kann die Anlage sehen
```