# ADR 002 – SQL-Datenzugriff mit Dapper

## Entscheidung

Dapper und Npgsql bilden Datenzugriff, Mapping und Transaktionen ab. DbUp verwaltet versionierte SQL-Skripte.

| Option | Vorteil | Nachteil |
| --- | --- | --- |
| Dapper und Npgsql | Mandantengrenze, Versionsprüfung und ON CONFLICT sind unmittelbar lesbar. | SQL, Mapping und Transaktionen liegen in unserer Verantwortung. |
| EF Core durchgängig | Mapping, Versionsprüfung und Migrationen in einem Framework. | Für konkurrierende Inserts ist ein expliziter Fehler- und Leseablauf nötig. |
| LINQ to DB | Typisierte SQL-Abstraktion mit PostgreSQL-Konfliktbehandlung. | Kritisches generiertes SQL muss getrennt geprüft werden. |

Eine reproduzierbare Regression gegenüber der Last-Baseline löst eine Diagnose aus. Ein Technologiewechsel kommt in Betracht, wenn die Datenzugriffsschicht messbar zum Problem beiträgt.