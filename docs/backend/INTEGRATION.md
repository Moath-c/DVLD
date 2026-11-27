# DVLD backend and database integration

This page describes the integrated application. See [Phase 4 quality and security](QUALITY.md) for credential behavior and migration instructions, and [Phase 5 release notes](../portfolio/RELEASE_NOTES.md) for dashboard, paging, and exports.

## Architecture

- **DVLD.Presentation** keeps the WinForms workspace, feature screens, and reusable dialogs. It validates form inputs, calls the Business layer, and refreshes grids after successful changes. It contains no SQL queries.
- **DVLD.Business** owns the domain records, session, permission checks, validation, and transaction order. `WorkspaceService` is split into account, read-model, and workflow files. `Passwords` implements the password policy and KDF.
- **DVLD.DataAccess** contains `SqlDatabase` for Windows-authenticated connections, SQL session settings, disposal, and transaction handling. `SqlRepository` owns named, parameterized ADO.NET queries and commands with explicit SQL parameter types.

Windows authenticates the connection to SQL Server. The user's DVLD password and business permissions control access inside the workspace. Screens use a database read model loaded on sign-in and refreshed on navigation and after writes. Photos are loaded on demand. Reports and dashboard counters come from SQL views. Business methods recheck the active account and permission before mutation. An unreachable database produces a controlled error and no demo session.

## Configure and deploy

1. Build on Windows with the .NET Framework 4.8 targeting pack and a C# 14 compiler. The repository uses the .NET 10 SDK for builds.
2. Close DVLD and run the current initializer as a SQL deployment principal from the repository root. Substitute your SQL Server instance for `LOCAL_SQL_INSTANCE`.

   ```powershell
   sqlcmd -S 'LOCAL_SQL_INSTANCE' -E -C -b -i Database/InitializeQuality.sql
   ```

   The current initializer handles a fresh installation or a supported replay of a project database. It checks the project marker and applies the schema, security, and country catalog in order. See [database setup](../database/SETUP.md) for prerequisites and isolated verification.
3. Configure the application connection string named `DVLD` in `DVLD.Presentation/App.config` before build, or in the generated `DVLD.Presentation.exe.config` beside the executable. `DVLD_CONNECTION_STRING` overrides that setting for the current process. A database name and Windows Authentication are required. The development default points to the local default instance, database `DVLD_Portfolio`, and trusts the local SQL certificate. Use `TrustServerCertificate=False` with a trusted SQL Server certificate for deployment.

### Assign SQL access to Windows identities

Have a SQL administrator map the intended Windows users or groups and grant the corresponding database role. Substitute a real Windows identity for each placeholder. If the login or user already exists, skip its creation.

```sql
USE [master];
CREATE LOGIN [YOURDOMAIN\DvldOperators] FROM WINDOWS;
CREATE LOGIN [YOURDOMAIN\DvldProvisioners] FROM WINDOWS;
GO
USE [DVLD_Portfolio];
CREATE USER [YOURDOMAIN\DvldOperators] FOR LOGIN [YOURDOMAIN\DvldOperators];
ALTER ROLE dvld_runtime ADD MEMBER [YOURDOMAIN\DvldOperators];
CREATE USER [YOURDOMAIN\DvldProvisioners] FOR LOGIN [YOURDOMAIN\DvldProvisioners];
ALTER ROLE dvld_provisioner ADD MEMBER [YOURDOMAIN\DvldProvisioners];
GO
```

The runtime role has the object and column permissions needed by the in-process business service. It cannot alter the schema, delete audit rows, or select the credential table directly. Credential routines expose only a single named credential at a time to the trusted Windows runtime identity. These Windows principals can still call allowed SQL operations directly. Deploy the desktop application and grant this database role only on trusted workstations. An environment with untrusted clients needs a separate trusted service boundary. SQL deployment rights remain separate from runtime access.

### Provision the first DVLD administrator

Run the built executable with **only** the `--provision-admin` flag while signed in to Windows as a provisioner. Use a distinct person record and username. Enter and confirm a password of 12–128 characters in the masked dialog. The action is transactional and requires there to be zero active, credentialed administrators. Normal login and business account management follow afterward.

```powershell
dotnet build DVLD.sln -c Release
Start-Process .\DVLD.Presentation\bin\Release\net48\DVLD.Presentation.exe -ArgumentList '--provision-admin'
```

Remove bootstrap access when it is no longer needed. Start DVLD without the flag and sign in with the username and password entered in the dialog. The Phase 2 demonstration users have no password records. Provision a real administrator through the dialog, and use **Users** to create subsequent accounts and assign one or more roles. The owner of an account can change their password using their current one. An authorized reset requires setting a fresh credential, which should be delivered to the user through an approved channel. Remember Me is disabled.

Passwords use PBKDF2-HMAC-SHA256 with a random 32-byte salt, 600,000 iterations, and a 32-byte output. SQL stores the salt, derived key, algorithm name, and JSON iteration count. The application clears local password textboxes on successful submission. Credentials and connection strings are excluded from audit events. The Business layer protects the last active administrator and reserves administrator permission changes for deployment. [Microsoft .NET Framework cryptography support](https://learn.microsoft.com/en-us/dotnet/framework/whats-new/) · [OWASP password storage guidance](https://cheatsheetseries.owasp.org/cheatsheets/Password_Storage_Cheat_Sheet.html)

## Workflows and transaction boundaries

- **Application and tests** — Creating a first-time application validates age and opens its subtype record. Booking locks the application and checks its next required stage. Failure leaves a historical result and permits a linked retake. Recording accepts an optional score from 0 to 100 and the actual time taken. Pass/fail is selected by the examiner. Cancellation closes outstanding appointments and records the final status.
- **Local licenses** — Issue first-time licenses after all required passes. **Renew** first creates a request tied to the current license. In **Tests**, book and record a vision pass for that renewal application. Return to **Local licenses → Renew** to complete it. Lost and damaged replacements preserve expiration. The predecessor update, successor, application transition, and audit entry commit together.
- **International licenses** — Use a valid ordinary car license. The issue date comes from the current UTC date. Expiration is capped by the local expiration date. Replacing an active international license requires explicit confirmation in the dialog and marks the original superseded in the same transaction as issuance.
- **Detention and release** — Workflows lock the local license and preserve the detention record. Release creates and completes the release application in the same transaction. The fine and release fee retain their original currency codes and amounts.
- **Accounts and settings** — Account, role, credential, and audit writes share a transaction. A common SQL account lock serializes administrative writes against permission-checked operations. Settings and fee edits are audited. Catalog changes apply to future records.
- Database key and trigger checks complement application validation. Workflow writes take narrowly scoped update locks. Duplicate and contention errors are mapped to actionable messages. A deadlock aborts the operation and the UI asks the operator to refresh and retry.

### Additive migration

`08_backend.sql` adds nullable `Tests.Score`, a `RenewalRequests` table, and a nullable `InternationalLicenses.ReplacedAtUtc` field. A renewal source validates the matching application, driver and class. The international trigger and view recognize superseded issues while preserving prior dates, fees, and lineage. The migration also installs the credential routines and scoped SQL roles. No historical Phase 2 row needs to be rewritten. Existing completed Phase 2 renewals remain readable without a renewal source row.

## Tests

```powershell
dotnet build DVLD.sln -c Debug
dotnet build DVLD.sln -c Release
.\Tests\Run.ps1
.\Tests\Run.ps1 -VerifyUi
```

The runner creates a uniquely named local test database and applies the same schema and backend migration. It generates fictional credentials and records, checks Business rules and SQL state, and retains the isolated test database for inspection. It requires deployment permissions to create the test database. The `-VerifyUi` variant also launches the real Release entry point on an interactive Windows desktop and drives WinForms controls against the isolated SQL database. Use the variant with or without UI coverage for a single test run.

The original Phase 3 verification passed 63 checks across password and connection validation, business and SQL integration, and WinForms. See the [current verification results](../portfolio/RELEASE_NOTES.md#local-verification) for the subsequent coverage and remaining limits.

## Limits

DVLD is a desktop portfolio application. The configurable fee amounts are fictional. There is no payment processing, credential recovery by email, or licensing law integration. Test appointments are entered in the Windows workstation's local time, with invalid or ambiguous times rejected. License date policy and SQL timestamps use UTC. See the [Phase 4 guide](QUALITY.md) for session and permission enforcement and the [Phase 5 notes](../portfolio/RELEASE_NOTES.md) for current list behavior and verification limits.
