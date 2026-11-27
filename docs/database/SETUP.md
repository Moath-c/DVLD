# SQL Server setup and verification

Use `Database/InitializeQuality.sql` for the current application. The [backend setup guide](../backend/INTEGRATION.md) explains Windows database roles and administrator provisioning. The [country data guide](COUNTRY_DATA.md) documents the dataset and its license.

## Prerequisites

Use a local Windows SQL Server instance. The scripts target SQL Server 2017 or newer with compatibility level 140 or higher and require SQL Server's nested triggers setting enabled. Verification used SQL Server 17.0.1000.7 Standard Developer Edition with Windows Authentication. Sign in to the current WinForms application with a provisioned DVLD account.

Use a Windows principal that can create a database and deploy its schema. Use `sqlcmd` or SQL Server Management Studio in **SQLCMD Mode**. The initializer's include paths resolve relative to the repository root. Run the CLI there if SSMS uses another working directory.

## Install the project database

From the repository root in PowerShell, substitute your SQL Server instance for `LOCAL_SQL_INSTANCE`.

```powershell
sqlcmd -S 'LOCAL_SQL_INSTANCE' -E -C -b -i Database/InitializeQuality.sql
```

`-E` uses Windows Authentication and `-b` returns an error exit code. `-C` trusts the certificate for this local development connection. For a properly trusted server certificate, use normal certificate verification. No database passwords are needed.

The initializer creates only `DVLD_Portfolio` and marks it as a project database. It refuses to adopt an unmarked database, including one left unmarked after a failed setup. Review an unmarked database manually. Deployment uses transactions, a project-specific lock, and a migration ledger. Replays reapply project-owned SQL definitions and grants while preserving existing records, fees, settings, country labels, and ledger timestamps.

| Order | Script | Purpose |
| --- | --- | --- |
| 1 | `00_create_database.sql` | Create and mark the target if absent, verify project ownership, and take the deployment lock. |
| 2 | `01_schema.sql` | Create the schemas, tables, and declarative constraints. |
| 3 | `02_integrity.sql` | Create indexes and workflow/history triggers. |
| 4 | `03_reference_data.sql` | Seed currencies, countries, seven classes, services, tests, permissions, and office defaults. |
| 5 | `04_views_and_access.sql` | Install reporting and history views and grant view access to narrowly scoped database roles. |
| 8 | `08_backend.sql` | Add workflows, runtime roles, and initial credential procedures. |
| 9 | `09_quality.sql` | Add current credential versions, throttling, and guarded runtime procedures. |
| 10 | `10_iso_countries.sql` | Add missing country codes using the pinned CLDR 49 English catalog. |
| Optional | `05_demo_data.sql` | Load fictional data once, against stock reference configuration. |
| Test | `Tests/Run.ps1` | Exercise the fresh catalog, application, SQL regression, and replay on an isolated database. |

The current initializer runs all deployment stages in order. To load the optional fictional fixture on a practice database with stock configuration, run the separate demo script.

```powershell
sqlcmd -S 'LOCAL_SQL_INSTANCE' -E -C -b -i Database/05_demo_data.sql
```

The fixture creates demo users without SQL logins or application credential records. For verification, run the test runner with a principal that can create an isolated database.

```powershell
.\Tests\Run.ps1 -Server 'LOCAL_SQL_INSTANCE' -VerifyUi
```

The runner creates a uniquely named database, checks the current country migration, and runs the SQL assertions in `06_verify.sql` before and after a full replay. The historical `07_verify_reexecution.sql` exercises the Phase 2 initializer as one stage of the isolated runner. Use the full runner so the current definitions are reapplied afterward. The Phase 1 mock login shown in the [historical prototype screenshot](../screenshots/sign-in.png) belongs to that prototype.

## Query examples

```sql
SELECT TotalPeople, TotalDrivers, ActiveLocalLicenses, PendingApplications, UpcomingTests, DetainedLicenses
FROM reporting.vw_Dashboard;

SELECT TOP (10) OccurredAtUtc, ActorName, ActionCode, EntityType, EntityKey
FROM reporting.vw_AuditHistory
ORDER BY OccurredAtUtc DESC, AuditLogId DESC;
```

The database includes three project reader roles. `dvld_report_reader` reads aggregate views. `dvld_operations_reader` reads licensing and application views containing operational personal data. `dvld_audit_reader` reads audit history. The [deployment guide](../backend/INTEGRATION.md#assign-sql-access-to-windows-identities) describes the separate runtime and provisioner roles used by the integrated application.

## Historical Phase 2 baseline

Windows Authentication connected to `local0`, and `DVLD_Portfolio` was absent before setup. Creation, seed loading, and both verification scripts ran successfully. The SQL suite passed **45 checks**, and re-execution preserved edited fee and office settings plus the demo data and deployment ledger. A separate two-session check held a pending application key in one transaction. A competing insert timed out, succeeded after the first rollback, and was rolled back without leaving a pending row.

The database contains **25 tables, 12 views, 62 indexes, 142 declarative constraints, and 10 triggers**. The index total includes 44 key-backed indexes and 18 additional indexes, 10 of them filtered. Constraint counts include primary keys, unique keys, foreign keys, checks, and defaults. The seeded dashboard reported six people, two drivers, one active local license, one pending application, one upcoming test, and one open detention immediately after loading. The upcoming count changes as the scheduled appointment passes.

This is a local functional verification on SQL Server 17. It does not establish production workload performance or compatibility with every earlier engine version.
