# ADR 001 – Migrationen vor dem API-Start

## Entscheidung

Ein einmaliger Compose-Dienst führt DbUp und die wiederholbaren Demo-Seeds aus. API und Worker warten auf erfolgreichen Abschluss. Der Migrationsdienst hält während des Laufs eine PostgreSQL-Sperre gegen einen zweiten Lauf auf derselben Datenbank.

## Optionen

| Option | Vorteil | Nachteil |
| --- | --- | --- |
| Getrennter Dienst | Eindeutiger Freigabepunkt, eigene DDL-Rechte, auf einen Kubernetes-Job übertragbar. | Zusätzlicher Startschritt und eigene Rolle. |
| Migration beim API-Start | Weniger Compose-Dienste. | Jeder Start hängt an der Migration. Parallele Instanzen brauchen dieselbe Koordination und DDL-Rechte. |

## Folgen

Bei einer fehlgeschlagenen Migration bleiben API und Worker gestoppt. Skripte laufen je Skript in einer Transaktion. Ein API-Rollback setzt Schemakompatibilität voraus. Destruktive Änderungen benötigen einen eigenen Wiederherstellungsplan.