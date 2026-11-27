# Portfolio release notes

## Dashboard, lists, and reporting

- Dashboard counters use the SQL reporting view. The application distribution and recorded pass/fail charts count all matching records. The issuance chart counts local and international records by UTC month. It covers the current month and the five preceding months. Test operators see the next six open appointments for pending applications. The Reports and audit permission controls the charts and audit events. All signed-in users can see the general office counters.
- People, Applications, Tests, and Audit history page in SQL. Each screen retains the active search, filter, and sort while going forward or back. Page sizes are 10, 25, 50, and 100. A change to the search, filter, sort, or page size starts at the first page. Matching counts are calculated in SQL. Sort keys come from fixed column lists with a unique ID as the tie-breaker. People pages include an indicator for photo presence. Photo bytes load only when the operator opens the relevant record.
- Search uses case-insensitive literal substrings. Deep offsets and broad substring matches can still require substantial scans. Concurrent inserts or updates can shift results between page requests. The smaller operational lists and existing workflow pickers continue to use their established loading behavior.
- The **Statistics** tab exports aggregate applications, license issuance, or test outcomes for the selected UTC period. Application periods use creation time, issuance periods use issued date, and test periods use appointment date. A test outcome report includes scheduled and closed appointments with their statuses. Counts are grouped by category, status or reason, and currency. Monetary totals are per currency and summarize the recorded fee field for that report. They are neither collected revenue nor currency conversions.
- PDF, Excel XLSX, and UTF-8 CSV include titles, the UTC period and generation date, headings, record counts, and currency totals. XLSX writes text as inline strings and money as numeric cells. CSV quotes and escapes text and neutralizes spreadsheet formula prefixes. Exports contain aggregate rows, with no audit entries or personal and credential fields. Opening the save dialog and generating the report both require current Reports and audit access. Cancelling the save dialog leaves the destination alone. PDF uses paginated raster pages for printable Unicode. PDF text selection and text extraction are unavailable.
- Export uses standard .NET Framework drawing, ZIP, XML, and file APIs. Phase 5 introduces no external package, dependency license, SQL migration, or repository license.

## Configuration and security

- Existing Phase 4 SQL schema and migrations support all Phase 5 queries. The production database and its administrator require no reset, reprovisioning, or data migration. Set the Windows-authenticated connection to your SQL Server by updating the executable config or defining DVLD_CONNECTION_STRING for the process. The default configuration uses the local default SQL instance. Use a trusted SQL Server certificate in deployed environments.
- The application checks the active DVLD session and permissions before protected queries and exports. Report and paging reads use parameterized SQL and authorization gates. Account-version handling, throttling, credential restrictions, and workflow transaction boundaries remain in the Phase 4 implementation. Trusted Windows database principals can still perform granted operations directly. See [Phase 4 quality and security](../backend/QUALITY.md) for the trust boundary and runtime roles.
- Settings → Appearance stores only Light or Dark in %LOCALAPPDATA%/DVLD/theme.txt for the current Windows profile. A running workspace reopens at Settings with the same DVLD session when the theme changes. A restart uses the saved choice. Credentials and reports are not stored with the theme preference.

## Designer and layout

| Surface | Editing approach |
| --- | --- |
| WorkspaceForm, LoginForm, EditDialog, and views under Features | Layouts in C# require runtime constructor arguments. Edit in source. |
| RecordGrid<T>, GridPage<T>, MetricCards, DashboardChart and DashboardCharts, PersonSearchControl, and PortfolioReports | Reusable, code-owned controls constructed with typed columns, callbacks, datasets, or a service. |
| BirthDateInput, NationalityInput, ProfilePortrait, ProfilePhotoEditor, and PersonCard | Have parameterless constructors and can be hosted as design surfaces when visible to the project. Their child layouts are defined in C#. |

No generated Designer layout files are present. This is a source-level review. Designer opening and serialization were outside the verified scope. The Light and Dark style checks cover primary text and actions. Windows-owned dialogs and title bars follow the Windows theme.

## Local verification

- Debug and Release built with zero warnings and zero errors. The publication remediation rerun passed 133 unit, integration, and WinForms checks, five country catalog assertions, and all 45 SQL regression assertions both before and after initialization replay. Another isolated database initialized with the former catalog passed four compatibility checks when replayed with the current initializer.
- The tests cover live authorization and session invalidation, the core licensing workflows, rollback and concurrent duplicate prevention, persistence, photo and date editing, country selection, dashboard figures, SQL paging, and all three export writers. The real WinForms entry point visited all eleven destinations and restarted against its isolated database. The runtime permission checks used SQL database user impersonation. A separate Windows runtime login was outside this test environment.
- The windows were visually reviewed from actual WinForms captures at 125% display scaling. Review included both palettes, the full workspace, a compact workspace, and a compact people dialog. The 100% and 150% configurations, screen readers, and high-volume load were outside the verified scope.
- The Phase 5 final acceptance rerun passed 39 independent checks. It exported the Applications report to PDF, XLSX, and CSV through the native Save dialog and compared all seven report groups and the currency totals with SQL. Excel opened the generated workbook, Windows rendered the PDF, and the CSV and workbook preserved formula-like input as text. The acceptance run also exercised cancellation and report access for a restricted account. Native export coverage was limited to the Applications report. The automated writer checks also cover output structure and multipage PDF.

## Owner acceptance

1. Point the Release executable at your existing database or a fictional practice database and sign in with an existing account. Verify the dashboard counters, charts, and recent activity against the known records. Use an upcoming appointment to confirm its local time. Try an account without Reports and audit access.
2. In **Settings → Appearance**, switch to Dark, resize the workspace, navigate back to Light, and restart after changing it again. Check keyboard focus, the grid headers, and native dialogs on each display you use.
3. Search People, change its photo filter, sort a column, and move between pages. Change the page size. Confirm the search and sort are kept. Repeat the status filters in Applications and Tests. Use the Audit history tab to combine an entity filter and search.
4. Open each statistics report, select a period, and export to PDF, XLSX, and CSV into a private folder. Compare rows, date period, total records, and per-currency fees. Cancel a second export and verify the previous file is intact. Repeat with a restricted account.
5. In an isolated database, choose a profile photo, paste an older birth date, and select a nationality. Reopen the record after restarting and check the values. Then replace and remove the photo. Follow a fictional application through its final license or use the regression runner.

## Reference data and publication

The current migration 010 uses the pinned Unicode CLDR 49 English territory catalog and ships the Unicode License V3 notice. It keeps the same 249 country codes and preserves existing labels and relationships. The development history contains the earlier seed and private commit metadata. The public release starts from a clean snapshot. [Country data and attribution](../database/COUNTRY_DATA.md) · [Manual publication procedure](PUBLICATION.md)

ProgrammingAdvices is credited for the educational project concept. A private provenance review compared the available course source, icons, backup files, and requirements document against the development snapshots. It also compared the working files in the original archive. The review found no matching course files or substantial exact source blocks. The course database backup was compared as a file. Its contents were outside the comparison. The current gallery uses fictional SQL records. The [Phase 1 sign-in image](../screenshots/sign-in.png) documents the historical mock prototype.
