# ADR 004 – Transaktionale Outbox mit Rebus

## Entscheidung

Die Anwendung schreibt das Event in ihrer fachlichen PostgreSQL-Transaktion. Ein getrennter Worker-Dienst aus demselben Image übernimmt die Übergabe an Rebus und die HTTP-Zustellung. Rebus nutzt zunächst PostgreSQL als Transport.

| Option | Vorteil | Nachteil |
| --- | --- | --- |
| Eigene Outbox mit Rebus | Fachlicher Commit ist in SQL nachvollziehbar. Der nachgelagerte Transport lässt sich wechseln. | Relay und wiederholbare Übergabe müssen wir abdecken. |
| Rebus-Outbox | Eigenen Übergabecode reduzieren. | Atomare Integration der Anwendungstransaktion muss für die Paketkombination nachgewiesen werden. |

Der Empfänger kann Duplikate über die Event-ID erkennen. Die fünf persistierten HTTP-Fehlschläge bleiben vom Transportfehlerbudget getrennt. Es gibt keine Garantie für die Reihenfolge der Webhooks. RabbitMQ kommt zur Wiedervorlage, wenn Messungen den PostgreSQL-Transport als Engpass zeigen.