# Learn the DVLD codebase

Use a local, isolated SQL instance and fictional records as you work through this guide. Start the application once, create a person, and follow a first-time application through issuance before reading the SQL. Then follow the same journey in code.

## 1. Solution structure

Open [DVLD.sln](../../DVLD.sln) and find the Presentation, Business, and DataAccess project references. Start at [Program.Main](../../DVLD.Presentation/Program.cs), which composes the service and opens sign-in. Read [WorkspaceService](../../DVLD.Business/WorkspaceService.cs) for the application-facing API and [SqlDatabase](../../DVLD.DataAccess/SqlDatabase.cs) for the SQL boundary. The [README architecture diagram](../../README.md#stack-and-architecture) shows the dependency direction.

**Exercise.** Trace where a connection setting becomes a live SQL connection. Identify which layers can run without WinForms.

## 2. C# and object-oriented concepts

Read [Models.cs](../../DVLD.Business/Models.cs) for classes, properties, nullable values, and enums such as ApplicationState and TestOutcome. In [PortfolioModels.cs](../../DVLD.Business/PortfolioModels.cs), follow the generic RecordPage<T> from a SQL result to an on-screen row, and identify which report operations use decimal. Review the partial WorkspaceService files to see one class organized into multiple files.

**Exercise.** Find where a person's domain model is mapped to the grid and where the actual photo bytes are loaded.

## 3. Windows Forms and User Controls

Open [WorkspaceForm](../../DVLD.Presentation/WorkspaceForm.cs) and follow Navigate. Read [RecordGrid<T>](../../DVLD.Presentation/Controls/RecordGrid.cs), [GridPage<T>](../../DVLD.Presentation/Controls/GridPage.cs), and the [person fields](../../DVLD.Presentation/Controls/PersonFields.cs). Follow Dock, Padding, TableLayoutPanel, and FlowLayoutPanel to see how a page and its child controls resize. [Designer notes](../portfolio/RELEASE_NOTES.md#designer-and-layout) explain where layouts are authored.

**Exercise.** Compare the paged People grid with the license history grid. Locate the control each reuses.

## 4. Events and delegates

In [PeopleScreens.cs](../../DVLD.Presentation/Features/People/PeopleScreens.cs), follow a button click to EditPerson, its save delegate, and the refresh callback. Read the [dialog class](../../DVLD.Presentation/Controls/Dialogs.cs) to see where validation keeps it open. In [GridPage.cs](../../DVLD.Presentation/Controls/GridPage.cs), follow a filter or sort change to a new server page.

**Exercise.** Set breakpoints on the People Save callback and WorkspaceService.SavePerson. Inspect what each layer knows.

## 5. SQL design and relationships

Start with the [ERD](../database/ERD.md) and [data dictionary](../database/DATA_DICTIONARY.md). Compare [01_schema.sql](../../Database/01_schema.sql) and [02_integrity.sql](../../Database/02_integrity.sql). Trace a person to their application, test attempts, driver, local license, and any predecessor licenses. Read [09_quality.sql](../../Database/09_quality.sql) for the later credential and session definitions.

**Exercise.** Locate the constraints that reject duplicate pending applications and duplicate open appointments. Identify the relationship that links a replacement to its predecessor.

## 6. ADO.NET

In [SqlDatabase.cs](../../DVLD.DataAccess/SqlDatabase.cs), follow Run through connection setup, transaction creation, command parameters, and disposal. Read Query and Row.Get<T> to see how a SqlDataReader becomes typed data. Note the SqlDbType, precision, and scale used for money.

**Exercise.** Trace the SQL parameter corresponding to a substring entered in People search. Try punctuation in the isolated instance.

## 7. Data Access Layer

Compare the data readers in [SqlRepository.Read.cs](../../DVLD.DataAccess/SqlRepository.Read.cs) with workflow writes in [SqlRepository.Workflows.cs](../../DVLD.DataAccess/SqlRepository.Workflows.cs). Read the page queries and report aggregations in [SqlRepository.Portfolio.cs](../../DVLD.DataAccess/SqlRepository.Portfolio.cs). Find the sort allowlist, distinct tie-breaking ID, and row total at the database boundary.

**Exercise.** Follow second-page requests with two identical names. Explain why both rows retain a deterministic order.

## 8. Business Layer

Read [WorkspaceService.Workflows.cs](../../DVLD.Business/WorkspaceService.Workflows.cs) and trace CreateLocalApplication and ScheduleTest. List the checks before each insert. Then compare BrowsePeople and BuildReport in [WorkspaceService.Portfolio.cs](../../DVLD.Business/WorkspaceService.Portfolio.cs). Identify how each method authorizes, queries, and maps.

**Exercise.** Locate the minimum-age guard and predict how it behaves one day before and on the threshold birthday.

## 9. Authentication and password hashing

Read [Passwords.cs](../../DVLD.Business/Passwords.cs), [WorkspaceService.Accounts.cs](../../DVLD.Business/WorkspaceService.Accounts.cs), and the credential definitions in [09_quality.sql](../../Database/09_quality.sql). Follow SignIn, CheckPassword, and StorePassword. Observe how PBKDF2 work factors, independent salts, fixed-time verification, and the account login throttle fit together.

**Exercise.** Inspect the password tests using generated fictional credentials. Explain why two equal passwords produce different hashes.

## 10. Authorization and sessions

Follow ReadSession and Write in [WorkspaceService.cs](../../DVLD.Business/WorkspaceService.cs). Compare live guard checks with button visibility in [WorkspaceForm.cs](../../DVLD.Presentation/WorkspaceForm.cs). Read ChangeOwnPassword and ResetPassword in [WorkspaceService.Accounts.cs](../../DVLD.Business/WorkspaceService.Accounts.cs), then the [trusted Windows principal boundary](../backend/QUALITY.md).

**Exercise.** Trace what happens if a signed-in examiner loses their test permission or an administrator resets their password.

## 11. Transactions and concurrency

Follow IssueFirstLicense, CompleteRenewal, IssueInternational, and Release in [WorkspaceService.Workflows.cs](../../DVLD.Business/WorkspaceService.Workflows.cs). Read Write and Run in [SqlDatabase.cs](../../DVLD.DataAccess/SqlDatabase.cs) and find locking queries in [SqlRepository.Workflows.cs](../../DVLD.DataAccess/SqlRepository.Workflows.cs).

**Exercise.** In the isolated test suite, locate the concurrent issuance and rollback tests. Name the audit and domain writes that must commit together.

## 12. Complete licensing workflows

1. Read CreateLocalApplication, ScheduleTest, RecordTest, and IssueFirstLicense in the [workflow service](../../DVLD.Business/WorkspaceService.Workflows.cs). In the [application UI](../../DVLD.Presentation/Features/Applications/ApplicationScreens.cs) and [test UI](../../DVLD.Presentation/Features/Tests/TestScreens.cs), follow the actions an operator takes.
2. Follow StartRenewal and CompleteRenewal. Then find ProcessLocalService and compare replacement and renewal dates in the [local license UI](../../DVLD.Presentation/Features/LocalLicenses/LocalLicenseScreens.cs).
3. Follow IssueInternational plus Detain and Release. Use the [business rules](../database/BUSINESS_RULES.md) to check eligibility, capped expiration, amounts, and historical relationships.

**Exercise.** Draw the state sequence for a failed written exam, a retake, a subsequent pass, and first-time issuance.

## 13. Testing

Start with [Tests/Run.ps1](../../Tests/Run.ps1) to see how a unique SQL database is initialized. Read [Tests/Program.cs](../../Tests/Program.cs) for integration checks, [PortfolioChecks.cs](../../Tests/PortfolioChecks.cs) for page and export assertions, [UiSmoke.cs](../../Tests/UiSmoke.cs) for actual WinForms exercises, and [06_verify.sql](../../Database/06_verify.sql) for SQL integrity checks.

**Exercise.** Add an isolated test for a denied operation. Verify that the corresponding table and audit count stay unchanged.

## 14. Git and deployment

Read the [setup instructions](../../README.md#set-up-and-run), [deployment guide](../backend/INTEGRATION.md#configure-and-deploy), and [.gitignore](../../.gitignore). Learn to use git status, git diff, and git log to understand a change before committing. Inspect the generated executable config and set up a separate Windows SQL runtime principal where available. Before deployment, build Release, archive the approved binaries, and keep runtime configuration and generated exports outside the repository.

**Exercise.** Document build, migration, role assignment, provisioning, verification, backup, and recovery steps for a fictional deployment.
