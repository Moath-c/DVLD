# Data dictionary

Tables are in `dvld`. Fields are required unless marked optional. Operational timestamps are UTC `datetime2(3)`. Civil dates use SQL `date`. Applications, appointments, issues, and detentions store applicable fee and fine snapshots as exact `decimal(12,3)` values. Display names and free text use `nvarchar`. Identifiers generated with `IDENTITY` are described below.

## Catalogs and settings

| Table | Columns and rules |
| --- | --- |
| `Countries` | `CountryCode char(2)` PK and uppercase two-letter code. `CountryName nvarchar(100)` is unique. |
| `Currencies` | `CurrencyCode char(3)` PK and uppercase three-letter code. `CurrencyName nvarchar(80)`. `DecimalPlaces tinyint` is 0–3. |
| `ApplicationTypes` | `ApplicationTypeCode varchar(24)` PK. `ApplicationTypeName nvarchar(100)` unique. `DefaultFee decimal(12,3)` ≥ 0, `CurrencyCode char(3)` FK, `IsActive bit` defaults true. |
| `LicenseClasses` | `LicenseClassId smallint` identity PK. `ClassCode varchar(24)` and `ClassName nvarchar(100)` are each unique. `MinimumAge tinyint` is 16–100, `ValidityYears tinyint` is 1–25, `DefaultIssueFee decimal(12,3)` ≥ 0, `CurrencyCode char(3)` FK, `IsActive bit` defaults true. |
| `TestTypes` | `TestTypeCode varchar(16)` PK. `TestTypeName nvarchar(80)` unique, `DefaultFee decimal(12,3)` ≥ 0, `CurrencyCode char(3)` FK. |
| `ApplicationTypeTests` | `ApplicationTypeCode varchar(24)` and `TestTypeCode varchar(16)` are FKs and together the PK. `SequenceNumber tinyint` is positive and unique within a service. |
| `SystemSettings` | `SettingsId tinyint` PK fixed to 1. `OfficeName nvarchar(100)` nonblank, `DefaultCurrencyCode char(3)` FK, `InternationalValidityYears tinyint` 1–5, `RecentActivityLimit tinyint` 3–25, `ShowSuccessDialogs bit`. |
| `SchemaMigrations` | `MigrationCode varchar(40)` PK. `AppliedAtUtc` defaults to UTC now. This is the deployment ledger, separate from application audit data. |

## Identity and authorization

| Table | Columns and rules |
| --- | --- |
| `People` | `PersonId int` identity PK. `NationalNumber nvarchar(32)` unique, case-insensitive and trimmed. `FullName nvarchar(160)` nonblank. `BirthDate date` on or after 1900-01-01 and on or before the creation date. Optional `CountryCode char(2)` FK, `Phone nvarchar(40)`, `Email nvarchar(254)`, `MailingAddress nvarchar(500)`, `ProfilePhoto varbinary(max)` limited to 5 MiB, and `ArchivedAtUtc`. `CreatedAtUtc` defaults to UTC now. |
| `Users` | `UserId int` identity PK. `PersonId int` is a unique FK. `Username nvarchar(80)` is unique and case-insensitive. `IsActive bit` defaults true, `CreatedAtUtc` defaults to UTC now. |
| `UserCredentials` | `UserId int` is PK and user FK. `PasswordHash varbinary(128)` and `PasswordSalt varbinary(64)` are each at least 16 bytes. `PasswordAlgorithm varchar(40)` is required, `AlgorithmParameters nvarchar(1000)` must be a JSON object, and `ChangedAtUtc` defaults to UTC now. Accounts may exist without credentials. |
| `Roles` | `RoleId smallint` identity PK. `RoleCode varchar(32)` and `RoleName nvarchar(80)` each unique. |
| `Permissions` | `PermissionId smallint` identity PK. `PermissionCode varchar(32)` unique. `PermissionName nvarchar(100)`. |
| `UserRoles` | `UserId int` and `RoleId smallint` FKs and composite PK. |
| `RolePermissions` | `RoleId smallint` and `PermissionId smallint` FKs and composite PK. |

## Applications and tests

| Table | Columns and rules |
| --- | --- |
| `Applications` | `ApplicationId int` identity PK. `PersonId int`, `ApplicationTypeCode varchar(24)`, `LicenseClassId smallint`, `CurrencyCode char(3)`, `CreatedByUserId int`, and `StatusChangedByUserId int` are FKs. `StatusCode varchar(12)` defaults to `PENDING` and also allows `COMPLETED` or `CANCELLED`. `ApplicationFee decimal(12,3)` ≥ 0, optional `Notes nvarchar(1200)`, `CreatedAtUtc` and `StatusChangedAtUtc` default to UTC now. |
| `ApplicationStatusHistory` | `StatusHistoryId bigint` identity PK. `ApplicationId int` and `ChangedByUserId int` FKs, `StatusCode varchar(12)`, `ChangedAtUtc`. Each status is unique per application. The application trigger writes the rows. |
| `LocalDrivingLicenseApplications` | `ApplicationId int` is both PK and FK. Identifies the first-time subtype. |
| `TestAppointments` | `AppointmentId int` identity PK. `ApplicationId int`, `TestTypeCode varchar(16)`, `CurrencyCode char(3)`, and `BookedByUserId int` FKs. `AttemptNumber smallint` starts at 1. Optional `PreviousAppointmentId int` participates in a composite same-application, same-stage FK. `BookedAtUtc` defaults to UTC now. `ScheduledAtUtc` is later than booking. `AppointmentStatus varchar(10)` defaults `OPEN` and allows `RECORDED` or `CANCELLED`. `TestFee decimal(12,3)` ≥ 0, optional `Notes nvarchar(1200)`. |
| `Tests` | `AppointmentId int` is PK and FK, allowing one result per appointment. `Passed bit`, `TakenAtUtc`, `RecordedAtUtc` defaulting to UTC now, `RecordedByUserId int` FK, optional `ResultNotes nvarchar(1200)`. Recording cannot precede taking the test. |

## Issuance, detentions and audit

| Table | Columns and rules |
| --- | --- |
| `Drivers` | `DriverId int` identity PK. `PersonId int` is a unique FK. `RegisteredAtUtc` defaults to UTC now. |
| `Licenses` | `LicenseId int` identity PK. `ApplicationId int` unique FK. `DriverId int`, `LicenseClassId smallint` and `CurrencyCode char(3)` FKs. Optional `PreviousLicenseId int` participates in a composite same-driver, same-class FK. `IssuedOn date`, `ExpiresOn date`, optional `SupersededAtUtc`, `IssueFee decimal(12,3)` ≥ 0. |
| `InternationalLicenses` | `InternationalLicenseId int` identity PK. `ApplicationId int` unique FK, `LocalLicenseId int` FK, optional `PreviousInternationalLicenseId int` self-FK. `IssuedOn date`, `ExpiresOn date`. Fee comes from the application snapshot. |
| `DetainedLicenses` | `DetentionId int` identity PK. `LicenseId int`, `DetainedByUserId int`, `FineCurrencyCode char(3)` FKs. `DetainedAtUtc` defaults to UTC now. `Reason nvarchar(500)` nonblank, `FineAmount decimal(12,3)` ≥ 0. `ReleasedAtUtc`, `ReleasedByUserId int` FK, and `ReleaseApplicationId int` FK are all nullable until release and then all required. |
| `AuditLogs` | `AuditLogId bigint` identity PK. `OccurredAtUtc` defaults to UTC now. Optional `ActorUserId int` FK permits a system event. `ActorName nvarchar(80)`, `ActionCode varchar(48)`, `EntityType varchar(48)`, `EntityKey nvarchar(80)` are nonblank. Optional `Details nvarchar(1200)`. |

## Read models

| View under `reporting` | Purpose |
| --- | --- |
| `vw_Dashboard` | One row with the six dashboard counts. |
| `vw_Applications` | Application lists and filters by applicant, type, class, or status. |
| `vw_ApplicationTestProgress` | One row per required stage and application, with the latest attempt. |
| `vw_TestHistory` | Appointment/result details, fees, and previous attempt IDs. |
| `vw_Drivers` | Driver list with active local license indicator. |
| `vw_LocalLicenseHistory` | Local license history, lineage, derived status, and separate application and issuance amounts. |
| `vw_InternationalLicenseHistory` | International history by driver, including qualifying and predecessor licenses. |
| `vw_DetentionHistory` | Fine and release history by local license. |
| `vw_AuditHistory` | Action, time, actor, and affected entity. Recent activity applies `TOP` and sort at the caller. |
| `vw_ApplicationStatistics` | Counts by service and application status. |
| `vw_LicenseStatistics` | Counts by local/international type and derived license status. |
| `vw_TestStatistics` | Counts by stage and appointment outcome. |

Foreign keys use SQL Server's default `NO ACTION` behavior. Filtered uniqueness covers pending applications, open appointments and detentions, first/current local licenses, and nonbranching predecessor links. Search/history indexes are focused on names, application person/status, future appointments, driver and detention history, and audit date/entity. Fee and actor display snapshots record the values at the time of the transaction, independent of later catalog or account edits.

Type labels, country names, role membership, and test sequence live in their own catalogs or junctions. Applications store current status for operational filtering and uniqueness. A trigger keeps that status and its historical event in sync. Local issues carry class and driver keys to enforce the predecessor relationship and current-license uniqueness, and issuance validates both against the application. International history derives the driver from the qualifying local issue.
