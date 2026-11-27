# DVLD — Driving License Management System

DVLD is a Windows Forms application for a fictional licensing office. It follows a person from registration and testing through local and international licensing, renewals, replacements, and detention. SQL Server stores records, settings, and audit events.

## Features

| Area | What you can do |
| --- | --- |
| Dashboard | See live application statuses, six months of local and international issuance, test outcomes, upcoming appointments, and authorized recent activity. |
| People and users | Manage people, nationality, profile photos, accounts, roles, and passwords. Search people without transferring their photo data to the list. |
| Applications and tests | Apply for one of seven configurable license classes. Schedule vision, written, and practical tests in sequence and preserve failed attempts and retakes. |
| Licenses | Issue first-time licenses, complete vision-verified renewals, replace lost or damaged licenses, issue international licenses, and review driver history. |
| Detention | Record fines and releases while preserving the original detention record. |
| Reporting | Filter authorized aggregate reports by report and period, then export the counts and per-currency fee totals to PDF, XLSX, or CSV. Search and page through audit history. |
| Settings | Configure the office, fees, and currencies. Choose a locally stored Light or Dark appearance. |

The configured fees are fictional. The application has no payment processor or government integration.

## Stack and architecture

C# · Windows Forms · .NET Framework 4.8 · ADO.NET · SQL Server

~~~mermaid
flowchart LR
    UI["DVLD.Presentation<br/>Forms and reusable controls"]
    BL["DVLD.Business<br/>Authorization and workflows"]
    DAL["DVLD.DataAccess<br/>Parameterized ADO.NET"]
    DB[("SQL Server<br/>DVLD_Portfolio · dvld")]
    UI --> BL --> DAL --> DB
~~~

| Path | Responsibility |
| --- | --- |
| DVLD.Presentation | Windows Forms shell, feature pages, reusable controls, and report file writers |
| DVLD.Business | Domain models, validation, account and permission checks, and transaction orchestration |
| DVLD.DataAccess | Connection management, typed parameters, reporting queries, and data mapping |
| Database | Idempotent setup, additive schema definitions, reference data, and SQL verification |
| Tests | Unit checks, SQL integration, and actual WinForms regression checks |
| docs | Design reference, engineering notes, screenshots, and learning guide |

[Database ERD](docs/database/ERD.md) · [Data dictionary](docs/database/DATA_DICTIONARY.md) · [Business rules](docs/database/BUSINESS_RULES.md) · [Country data and license](docs/database/COUNTRY_DATA.md) · [Learning guide](docs/learning/PROJECT_GUIDE.md)

## Set up and run

1. Use Windows, the .NET Framework 4.8 Developer Pack, and a C# 14-capable compiler such as the .NET 10 SDK. Have an accessible SQL Server instance and the SQL command-line tools available.
2. From the repository root, initialize the database as an authorized SQL deployment principal. Replace LOCAL_SQL_INSTANCE with the instance name. Existing Phase 4 databases can be reused. Replaying the initializer preserves their saved country labels.

   ~~~powershell
   sqlcmd -S 'LOCAL_SQL_INSTANCE' -E -C -b -i Database/InitializeQuality.sql
   dotnet build DVLD.sln -c Release
   ~~~

3. Configure the Windows-authenticated connection in the generated DVLD.Presentation.exe.config or use a process-local override. The source default points to the local default instance and DVLD_Portfolio. Replace LOCAL_SQL_INSTANCE in the example. TrustServerCertificate=True is for a local development instance with a self-signed certificate. Use a trusted server certificate and TrustServerCertificate=False for deployment.

   ~~~powershell
   $env:DVLD_CONNECTION_STRING = 'Data Source=LOCAL_SQL_INSTANCE;Initial Catalog=DVLD_Portfolio;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Connect Timeout=5'
   ~~~

4. Have the SQL administrator assign the separate dvld_runtime and dvld_provisioner database roles to the appropriate Windows principals. For a fresh installation, run the provisioning dialog once from a Windows provisioner account. Enter a unique username and a 12–128 character password in the masked fields. Installations with an existing active administrator continue using that account.

   ~~~powershell
   Start-Process .\DVLD.Presentation\bin\Release\net48\DVLD.Presentation.exe -ArgumentList '--provision-admin'
   ~~~

5. Start the application normally and sign in with the provisioned DVLD account. The demonstration SQL rows have no credentials. From Visual Studio, set DVLD.Presentation as the startup project and press **F5**.

   ~~~powershell
   .\DVLD.Presentation\bin\Release\net48\DVLD.Presentation.exe
   ~~~

[SQL roles, secure provisioning, and deployment](docs/backend/INTEGRATION.md) · [Phase 4 migration and account security](docs/backend/QUALITY.md) · [Database setup and versioning](docs/database/SETUP.md)

## Core workflows

- **First local license.** Create the application in **Applications**. Book and record vision, written, and practical tests in **Tests**. Once all required tests pass, use **Local licenses → Issue first-time license**.
- **Renewal and replacement.** Start **Renew**, complete the renewal application's vision test, and return to **Renew**. The lost and damaged replacement paths preserve predecessor records and expiration.
- **International issuance.** Start with a valid, non-detained ordinary car license. Confirm any replacement of an existing active international license.
- **End a detention.** Select the detained license and record its release. The system completes the release application and preserves the original event with its fee currency.

[Workflow and transaction details](docs/backend/INTEGRATION.md)

## Verify the application

Run the suite from an interactive Windows session. The runner creates a uniquely named isolated SQL database with fictional records and retains it for inspection. Use an authorized SQL test principal and replace LOCAL_SQL_INSTANCE with your instance name. Omit -VerifyUi for unit and integration checks without opening windows.

~~~powershell
dotnet build DVLD.sln -c Debug
dotnet build DVLD.sln -c Release
.\Tests\Run.ps1 -Server 'LOCAL_SQL_INSTANCE' -VerifyUi
~~~

[Owner acceptance and verification coverage](docs/portfolio/RELEASE_NOTES.md)

## Screenshot gallery

The Phase 5 gallery shows the current SQL-backed application with fictional records in an isolated database.

| Dashboard · Light | Dashboard · Dark |
| --- | --- |
| ![Light dashboard](docs/screenshots/phase-5/dashboard-light.png) | ![Dark dashboard](docs/screenshots/phase-5/dashboard-dark.png) |
| [People and pagination](docs/screenshots/phase-5/people-dark.png) | [Reporting and export](docs/screenshots/phase-5/reports-dark.png) |

[Compact dashboard](docs/screenshots/phase-5/dashboard-compact.png) · [Photo and nationality editing](docs/screenshots/phase-5/edit-person.png)

The older Phase 1 images in `docs/screenshots` show the historical mock prototype, including its demo sign-in. The current application uses the account provisioning flow above. [Phase 1 mock sign-in](docs/screenshots/sign-in.png)

## Limitations and acknowledgment

DVLD is a desktop portfolio application. Trusted Windows runtime principals can use the SQL operations granted to them directly. Deploy it only on trusted workstations. The PDF report is printable and renders Unicode, with raster pages. [Release notes and report formats](docs/portfolio/RELEASE_NOTES.md)

The project concept and licensing workflow inspiration come from ProgrammingAdvices and its original DVLD educational project. This repository implements its own WinForms interface, relational schema, authentication, and tests. Country labels are derived from Unicode CLDR 49 under Unicode License V3. [ProgrammingAdvices project](https://www.programmingadvices.com/p/19-fullrealproject) · [Country data attribution and terms](docs/database/COUNTRY_DATA.md)
