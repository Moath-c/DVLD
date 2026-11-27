# Phase 4 quality and security

## Defects and fixes

| Defect | Cause and repair |
| --- | --- |
| Choose Photo left initials on screen | The picture box had loaded the bitmap, but the docked initials label was in front. A shared portrait control now shows exactly one layer and explicitly places the image in front. Replacing or clearing a photo disposes the previous bitmap. |
| Selecting an older birth year was awkward | The form used only a segmented picker. Add/Edit Person and first-administrator provisioning now share a text field that accepts typed or pasted `dd/MM/yyyy`, with a calendar available next to it or through Alt+Down. Dates before 1900, impossible dates, and future dates are rejected. |
| Nationality had four choices | Phase 2 seeded four country rows. The new catalog adds the rest of the 249 ISO 3166-1 alpha-2 entries. Search by English name or type a two-letter code. New records default to Jordan. Editing an existing record preserves its code or its unspecified selection. The field is labeled **Nationality** and records declared nationality. Historical values are preserved as entered. |
| The person dialog needed vertical scrolling for routine entry | The original single column mixed the preview with the main fields. The new two-column form groups identity and contact fields beside the preview, and keeps Save and Cancel in the footer. |
| Password changes left other workspaces open | A session was previously identified by the user ID alone. Each sign-in now uses a database credential version. Password changes, resets, and deactivation rotate it. Reactivating an account requires a new sign-in. |
| Revoked roles could still see previously cached information | Sensitive snapshots and actions now check the current session and permissions before returning records or writing changes. The workspace also checks its authorization periodically and closes protected dialogs when it changes. |
| Replacing a local license could strand a pending renewal | The replacement workflow now checks the locked predecessor for a pending renewal. Complete or cancel that request before replacing the license. |

Photos support PNG, JPEG, BMP, and GIF, with limits of 5 MiB and 4096 × 4096 pixels. Corrupt selections leave the previous preview intact. An unreadable legacy photo falls back to initials and can be removed or replaced. The current seed uses Unicode CLDR 49 English labels for the same country codes. Existing databases retain their saved labels. [Country data and license](../database/COUNTRY_DATA.md)

## Security review

- Password verification still uses PBKDF2-HMAC-SHA256 with a random 32-byte salt and a fixed-length comparison without a data-dependent early exit. The 12–128 character policy remains. An own-password change requires the current password and a different new password. Checked password material is cleared from reusable byte buffers.
- SQL reserves login attempts before the expensive password derivation. The limits are five attempts per known account and thirty attempts per original Windows principal in a 60-second window. The Windows limit includes unknown names. An accepted sign-in resets the account window, and credential writes reset it as well. The login message is shared across incorrect credentials, inactive accounts, and throttled attempts. An already throttled request skips the KDF, so this is not a constant-time network protocol.
- The runtime role can call the throttled credential routine. It cannot call the old unrestricted credential lookup or write the throttle table directly. Account activation goes through a routine that rotates the credential version. The credential table remains unreadable through a direct runtime SELECT.
- SQL commands were reviewed for parameter binding. The repository uses typed `SqlParameter` values for identifiers, input text, money, dates, and binary data. In-memory search does not concatenate user text into SQL. Credential routines use static SQL. Database failure messages presented to the UI are controlled, and audit events exclude passwords, password material, and connection strings.
- Business checks run inside the same transaction as protected writes. A shared account lock ensures authorization changes cannot cross the permission check and commit window. Existing unique keys and workflow triggers continue to enforce integrity. Security checks protect new reads and actions. Information already displayed before revocation cannot be recalled.
- **Trust boundary.** Trusted Windows runtime principals can still use their granted database operations directly. In-process DVLD authorization does not constrain such direct connections. The SQL permission review and Business workflows used a database-level runtime user under `EXECUTE AS USER` on isolated connections, with no schema ownership or server privileges. A separate Windows login was outside the tested environment. A deployment with untrusted clients needs a separate trusted service boundary. [Microsoft SQL Server impersonation scope](https://learn.microsoft.com/en-us/sql/t-sql/language-elements/execute-transact-sql)

## Migrate or recover

With DVLD closed, take and verify a SQL Server backup using the owner's standard backup location and policy. For an existing Phase 3 project database, run the additive scripts from the repository root. Replace `LOCAL_SQL_INSTANCE` with your SQL Server instance.

```powershell
sqlcmd -S 'LOCAL_SQL_INSTANCE' -E -C -b -i Database/09_quality.sql
sqlcmd -S 'LOCAL_SQL_INSTANCE' -E -C -b -i Database/10_iso_countries.sql
```

For a fresh installation or full supported replay, run `Database/InitializeQuality.sql`. It applies the older definitions before the Phase 4 definitions. Using the older Phase 2 or Phase 3 initializer alone can restore superseded routines or grants.

Migration 009 adds credential versions, login-attempt windows, credential and activation routines, and an index on renewal sources. Existing password hashes and account records are preserved. Migration 010 adds missing country codes and retains existing labels and references. If an existing custom label collides with the catalog's unique name constraint, SQL rolls the migration back. Review the conflict with the owner before retrying.

Both scripts validate the project database marker and remain safely rerunnable. If a script fails, keep the application closed, review the SQL error, and rerun that migration after fixing the cause. Preserve the existing database if recovery requires a backup restore. Restore to a separate database name for inspection and validation, and have the owner authorize any production restore separately.

## Windows Forms Designer review

The project builds layouts in C# and has no generated `.Designer.cs` layout files. `BirthDateInput`, `NationalityInput`, `ProfilePortrait`, `ProfilePhotoEditor`, and `PersonCard` have parameterless constructors and can serve as design-hostable controls. Their internally constructed child layouts remain code-owned. `WorkspaceForm`, `LoginForm`, `EditDialog`, and `PersonSearchControl` require runtime arguments. The generic grids and metric cards also require configuration at runtime. Edit these layouts in source. This is a source-level compatibility review. Visual Studio Designer loading and serialization were outside the verification.

## Owner acceptance

1. Build Release and open DVLD normally. Use your existing administrator account. Deployment does not require changing the account's password.
2. In **People → Add person**, verify Jordan is preselected. Type or paste an older date using `dd/MM/yyyy`, try the calendar, and search for a nationality by name or code. Try an impossible date and confirm the inline error clears when corrected.
3. Choose a supported photo and confirm it appears immediately. Save the record, reopen DVLD, and inspect it. Replace the photo, save again, then remove it and verify the initials return. Use a disposable person record for this check.
4. In an isolated database with a test account, open two workspaces. Reset or change that account's password and verify the other workspace loses access. Try permission revocation on an open sensitive screen. Avoid testing password throttling against your only administrator.
5. Resize the person dialog or move it to displays at 100%, 125%, and 150% where available. Check that its date controls and footer remain usable.

Run the automated suite with `.\Tests\Run.ps1 -VerifyUi`. Use `-CaptureDirectory` with a local output directory for captures of fictional test records. Mutation tests use uniquely named local SQL databases.

## Local verification

- Debug and Release built with zero warnings and zero errors. The standalone sign-in and administrator provisioning windows opened. No owner credentials were entered or changed.
- The isolated suite passed 86 unit, integration, and WinForms checks. The 45 Phase 2 SQL regression assertions passed before and after reapplying the full initializer. Re-execution also preserved settings and the migration ledger.
- WinForms automation selected a file through the native picker, confirmed immediate preview and corrupt-file handling, then checked photo, older birth date, and nationality in a new process. It also verified photo replacement and removal, the calendar selection event, eleven navigation destinations, and Save and Cancel in a 680 × 405 dialog.
- I visually reviewed the original Phase 3 profile card with a synthetic image already assigned, and both after captures from the running Phase 4 app. The after captures used 125% scaling, which was the setting on both available monitors. The 100% and 150% configurations and full keyboard and screen-reader coverage were outside the verified scope.

[Before photo preview](../screenshots/phase-4/before-photo.png) · [Add person](../screenshots/phase-4/add-person.png) · [Edit person](../screenshots/phase-4/edit-person.png)
