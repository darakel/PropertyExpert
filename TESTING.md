# Den Dienst testen

## Im Browser ausprobieren

Nach `podman compose -p propertyexpert up --build -d` [Swagger UI öffnen](http://localhost:8080/swagger/index.html). Die Demo aktiviert die Oberfläche mit `Demo__EnableSwagger=true`. Der API-Key wird am Button **Authorize** einmal pro Sitzung gesetzt. Verwende `demo-key-a` für Versicherer A und `demo-key-b` für B.

Falls Windows den Podman-Port 8080 nicht erreicht, starte `.\tools\swagger-podman-tunnel.ps1` in einem zweiten PowerShell-Fenster und öffne [Swagger auf Port 18080](http://127.0.0.1:18080/swagger/index.html). Der Tunnel bindet nur an die lokale Windows-Adresse. Lass das Fenster während der Demo offen.

1. `GET /api/assessment-requests` aufklappen, **Try it out** anklicken und **Execute** wählen. Eine leere Liste ist bei frischer Datenbank normal.
2. Unter `POST /api/assessment-requests` den folgenden JSON-Body verwenden. Eine neue externe ID und das aktuelle UTC-Datum verwenden. Aus der Antwort die Auftrags-ID und den ETag kopieren.
3. Bei `POST /api/assessment-requests/{id}/transitions` die ID eintragen. Im Feld **If-Match** den ETag mit Anführungszeichen einfügen, etwa `"1"`. Ein Auftrag mit Status `Open` kann mit `{"action":"Start"}` nach `InReview` wechseln.

```json
{
  "externalOrderId": "swagger-demo-01",
  "countryCode": "DE",
  "currency": "EUR",
  "estimatedDamageAmount": 100,
  "damageType": "Water",
  "incidentDate": "YYYY-MM-DD",
  "documents": ["DamagePhoto", "Invoice"]
}
```

## 1. Durchgängiger Test mit Podman unter Windows

PowerShell im PropertyExpert-Ordner öffnen. Die Podman-Maschine muss laufen.

```powershell
podman compose -p propertyexpert up --build -d
.\tools\smoke-podman.ps1
```

Der Smoke-Test läuft im Compose-Netzwerk. Der Zugriff auf den veröffentlichten Windows-Port ist dafür nicht nötig. Das Skript legt pro Lauf einen eigenen Demo-Auftrag an. Erwartet werden diese Ergebnisse.

| Schritt | Erwartung |
| --- | --- |
| Anlage ohne API-Key | `401` |
| Anlage mit Key A und ohne Dokumente | `201`, `AwaitingDocuments`, ETag `"1"` |
| Auftrag oder Historie mit Key B lesen | `404` |
| Dokumente ohne `If-Match` hinzufügen | `428` |
| Foto und Rechnung mit aktuellem ETag hinzufügen | `200`, `Open`, `AutomaticReview`, ETag `"2"` |
| `Start` mit dem alten ETag | `412` |
| `Start` und `Complete` jeweils mit dem neuesten ETag | `200`, zuletzt `Completed` und ETag `"4"` |
| Nach Abschluss Dokumente mit aktuellem ETag hinzufügen | `409` |
| Ursprüngliche Anlage unverändert wiederholen | `200`, gleiche Auftrags-ID, aktueller Status und ETag |
| Anlagedaten mit derselben externen ID ändern | `409` mit `externalOrderId` |
| Historie mit Key A lesen | Genau vier Einträge in erwarteter Reihenfolge |
| Webhook-Zustellung | Vier zur ID gehörende Events in PostgreSQL mit Status `Delivered` |

```powershell
podman compose -p propertyexpert logs --tail 30 migrate api worker receiver
podman compose -p propertyexpert down
```

`down` behält das Datenbank-Volume. Beim nächsten Start sind frühere Smoke-Aufträge weiterhin vorhanden. Jeder Lauf erzeugt eine neue externe ID.

## 2. Automatisierte Tests und Coverage

Der Testlauf startet eine eigene PostgreSQL-Instanz über Testcontainers. Er verwendet weder die Compose-Demo-Datenbank noch deren Daten.

```powershell
podman pull mcr.microsoft.com/dotnet/sdk:11.0
.\tools\test-podman.ps1
```

Mit lokalem .NET 11 und laufendem Docker genügt alternativ:

```powershell
dotnet test --settings coverage.runsettings --collect:"XPlat Code Coverage"
```

Der Podman-Runner legt den Cobertura-Bericht unter `TestResults/<Lauf-ID>/coverage.cobertura.xml` ab. Beim nativen Aufruf liegt er standardmäßig unter dem Testprojekt. Besonders aufschlussreich sind die Fachtests:

| Fragestellung | Wo sie geprüft wird |
| --- | --- |
| Legen zwei API-Instanzen denselben Auftrag nur einmal an? | [IntakeTests.cs](tests/PropertyExpert.Tests/Database/IntakeTests.cs) |
| Gewinnt nur eine Änderung mit demselben ETag? | [LifecycleTests.cs](tests/PropertyExpert.Tests/Database/LifecycleTests.cs) |
| Rollt ein Outbox-Schreibfehler auch Auftrag und Audit zurück? | [ContractTests.cs](tests/PropertyExpert.Tests/Database/ContractTests.cs) |
| Bleibt eine spät committete Anlage beim Blättern draußen? | [PaginationTests.cs](tests/PropertyExpert.Tests/Database/PaginationTests.cs) |
| Werden die Retry-Abstände eingehalten und kann B zustellen, während A wartet? | [NotificationTests.cs](tests/PropertyExpert.Tests/Database/NotificationTests.cs) |
| Bleibt ein Rebus-Transportfehler vom HTTP-Fehlerzähler getrennt? | [DeadLetterTests.cs](tests/PropertyExpert.Tests/Database/DeadLetterTests.cs) |

## 3. ETags verstehen und prüfen

PostgreSQL speichert pro Auftrag `version bigint NOT NULL DEFAULT 1`. Die API erzeugt daraus die HTTP-Schreibweise. Aus Versionsnummer `1` wird der Header `ETag: "1"`. Die Anführungszeichen sind Teil des Headers. Für eine Änderung sendet der Client denselben Wert in `If-Match: "1"`.

Beim Schreiben vergleicht PostgreSQL die erwartete Version mit der aktuellen Version und erhöht sie im selben Update:

```sql
UPDATE assessment.requests
SET version = version + 1
WHERE corporation_id = @corporation AND id = @Id AND version = @Version
RETURNING version;
```

Die tatsächliche Abfrage speichert im selben Update auch die fachlichen Änderungen. Audit und gegebenenfalls das Outbox-Event gehören zur selben Transaktion. Wenn zwei Aufrufe mit `If-Match: "1"` konkurrieren, schreibt einer Version 2. Der andere findet beim Update keine Zeile mit Version 1 und erhält `412`. Diese Prüfung in PostgreSQL schützt auch bei mehreren API-Instanzen. Der Zähler ist klein, deterministisch und wird bei jeder erfolgreich gespeicherten Änderung erhöht.

- `428` bedeutet, dass `If-Match` fehlt.
- `412` bedeutet, dass die übergebene Version veraltet ist. Der Client liest den Auftrag neu und entscheidet mit dem aktuellen Stand, ob er die Änderung wiederholt.
- `409` bedeutet bei gültigem ETag, dass die Änderung fachlich verboten ist, etwa bei Dokumenten nach dem Abschluss.

Der Wert gehört immer zur jeweiligen Auftrags-ID. Zwei verschiedene Aufträge können gleichzeitig ETag `"1"` haben. Die externe Bestell-ID hat eine eigene Aufgabe: Sie verhindert eine doppelte Anlage. Das [Ablaufdiagramm](architecture/flows.md) zeigt den Unterschied.

**Im Code:** [Versionsspalte](src/PropertyExpert.Api/Storage/Sql/003_assessments.sql), [ETag-Erzeugung](src/PropertyExpert.Api/AssessmentRequests/Endpoints/AssessmentResponseMapping.cs), [HTTP-Prüfung](src/PropertyExpert.Api/AssessmentRequests/Endpoints/MutationEndpoints.cs) und [bedingtes Update](src/PropertyExpert.Api/AssessmentRequests/Persistence/AssessmentChanges.cs).