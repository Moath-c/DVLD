IF DB_NAME() <> N'DVLD_Portfolio' OR
   APPLOCK_MODE('public', N'DVLD_Portfolio.deploy', 'Session') <> 'Exclusive'
    THROW 51001, 'Run this stage through Database/Initialize.sql.', 2;

BEGIN TRANSACTION;
GO

CREATE OR ALTER VIEW reporting.vw_Applications AS
SELECT a.ApplicationId, a.PersonId, p.NationalNumber, p.FullName, a.ApplicationTypeCode, t.ApplicationTypeName,
    a.LicenseClassId, c.ClassCode, c.ClassName, a.StatusCode, a.CreatedAtUtc, a.StatusChangedAtUtc,
    a.ApplicationFee, a.CurrencyCode
FROM dvld.Applications a
JOIN dvld.People p ON p.PersonId = a.PersonId
JOIN dvld.ApplicationTypes t ON t.ApplicationTypeCode = a.ApplicationTypeCode
JOIN dvld.LicenseClasses c ON c.LicenseClassId = a.LicenseClassId;
GO

CREATE OR ALTER VIEW reporting.vw_TestHistory AS
SELECT t.AppointmentId, t.ApplicationId, a.PersonId, p.FullName, t.TestTypeCode, ty.TestTypeName,
    t.AttemptNumber, t.PreviousAppointmentId, t.BookedAtUtc, t.ScheduledAtUtc, t.AppointmentStatus,
    r.Passed, r.TakenAtUtc, r.RecordedAtUtc, t.TestFee, t.CurrencyCode,
    CASE WHEN r.Passed = 1 THEN 'Passed' WHEN r.Passed = 0 THEN 'Failed'
         WHEN t.AppointmentStatus = 'CANCELLED' THEN 'Cancelled' ELSE 'Scheduled' END AS DisplayStatus
FROM dvld.TestAppointments t
JOIN dvld.Applications a ON a.ApplicationId = t.ApplicationId
JOIN dvld.People p ON p.PersonId = a.PersonId
JOIN dvld.TestTypes ty ON ty.TestTypeCode = t.TestTypeCode
LEFT JOIN dvld.Tests r ON r.AppointmentId = t.AppointmentId;
GO

CREATE OR ALTER VIEW reporting.vw_ApplicationTestProgress AS
SELECT a.ApplicationId, rules.TestTypeCode, types.TestTypeName, rules.SequenceNumber,
    latest.AppointmentId AS LatestAppointmentId, latest.AttemptNumber,
    CASE WHEN latest.Passed = 1 THEN 'Passed' WHEN a.StatusCode = 'CANCELLED' THEN 'Closed'
         WHEN latest.AppointmentStatus = 'OPEN' THEN 'Scheduled' WHEN latest.Passed = 0 THEN 'Failed'
         ELSE 'Awaiting appointment' END AS StageStatus
FROM dvld.Applications a
JOIN dvld.ApplicationTypeTests rules ON rules.ApplicationTypeCode = a.ApplicationTypeCode
JOIN dvld.TestTypes types ON types.TestTypeCode = rules.TestTypeCode
OUTER APPLY
(
    SELECT TOP (1) t.AppointmentId, t.AttemptNumber, t.AppointmentStatus, r.Passed
    FROM dvld.TestAppointments t LEFT JOIN dvld.Tests r ON r.AppointmentId = t.AppointmentId
    WHERE t.ApplicationId = a.ApplicationId AND t.TestTypeCode = rules.TestTypeCode
    ORDER BY t.AttemptNumber DESC
) latest;
GO

CREATE OR ALTER VIEW reporting.vw_LocalLicenseHistory AS
SELECT l.LicenseId, l.ApplicationId, l.DriverId, d.PersonId, p.NationalNumber, p.FullName, l.LicenseClassId,
    c.ClassCode, c.ClassName, l.IssuedOn, l.ExpiresOn, l.PreviousLicenseId, l.SupersededAtUtc,
    a.ApplicationTypeCode AS IssueReasonCode, a.ApplicationFee, a.CurrencyCode AS ApplicationCurrencyCode,
    l.IssueFee, l.CurrencyCode AS IssueCurrencyCode,
    CASE WHEN l.SupersededAtUtc IS NOT NULL THEN 'Superseded'
         WHEN x.DetentionId IS NOT NULL THEN 'Detained'
         WHEN l.ExpiresOn < CONVERT(date, SYSUTCDATETIME()) THEN 'Expired'
         WHEN l.IssuedOn > CONVERT(date, SYSUTCDATETIME()) THEN 'Not effective'
         ELSE 'Active' END AS LicenseStatus
FROM dvld.Licenses l
JOIN dvld.Drivers d ON d.DriverId = l.DriverId
JOIN dvld.People p ON p.PersonId = d.PersonId
JOIN dvld.LicenseClasses c ON c.LicenseClassId = l.LicenseClassId
JOIN dvld.Applications a ON a.ApplicationId = l.ApplicationId
LEFT JOIN dvld.DetainedLicenses x ON x.LicenseId = l.LicenseId AND x.ReleasedAtUtc IS NULL;
GO

CREATE OR ALTER VIEW reporting.vw_InternationalLicenseHistory AS
SELECT i.InternationalLicenseId, i.ApplicationId, i.LocalLicenseId, i.PreviousInternationalLicenseId,
    l.DriverId, d.PersonId, p.NationalNumber, p.FullName, i.IssuedOn, i.ExpiresOn,
    a.ApplicationFee, a.CurrencyCode,
    CASE WHEN i.ExpiresOn < CONVERT(date, SYSUTCDATETIME()) THEN 'Expired'
         WHEN i.IssuedOn > CONVERT(date, SYSUTCDATETIME()) THEN 'Not effective'
         ELSE 'Active' END AS LicenseStatus
FROM dvld.InternationalLicenses i
JOIN dvld.Licenses l ON l.LicenseId = i.LocalLicenseId
JOIN dvld.Applications a ON a.ApplicationId = i.ApplicationId
JOIN dvld.Drivers d ON d.DriverId = l.DriverId
JOIN dvld.People p ON p.PersonId = d.PersonId;
GO

CREATE OR ALTER VIEW reporting.vw_DetentionHistory AS
SELECT x.DetentionId, x.LicenseId, l.DriverId, d.PersonId, p.NationalNumber, p.FullName,
    x.DetainedAtUtc, x.DetainedByUserId, x.Reason, x.FineAmount, x.FineCurrencyCode,
    x.ReleasedAtUtc, x.ReleasedByUserId, x.ReleaseApplicationId,
    CASE WHEN x.ReleasedAtUtc IS NULL THEN 'Detained' ELSE 'Released' END AS DetentionStatus
FROM dvld.DetainedLicenses x
JOIN dvld.Licenses l ON l.LicenseId = x.LicenseId
JOIN dvld.Drivers d ON d.DriverId = l.DriverId
JOIN dvld.People p ON p.PersonId = d.PersonId;
GO

CREATE OR ALTER VIEW reporting.vw_Drivers AS
SELECT d.DriverId, d.PersonId, p.NationalNumber, p.FullName, d.RegisteredAtUtc,
    CASE WHEN EXISTS
         (SELECT 1 FROM reporting.vw_LocalLicenseHistory l WHERE l.DriverId = d.DriverId AND l.LicenseStatus = 'Active')
         THEN 'Active license' ELSE 'No active license' END AS DriverStatus
FROM dvld.Drivers d JOIN dvld.People p ON p.PersonId = d.PersonId;
GO

CREATE OR ALTER VIEW reporting.vw_AuditHistory AS
SELECT AuditLogId, OccurredAtUtc, ActorUserId, ActorName, ActionCode, EntityType, EntityKey, Details
FROM dvld.AuditLogs;
GO

CREATE OR ALTER VIEW reporting.vw_Dashboard AS
SELECT
    (SELECT COUNT_BIG(*) FROM dvld.People WHERE ArchivedAtUtc IS NULL) AS TotalPeople,
    (SELECT COUNT_BIG(*) FROM dvld.Drivers) AS TotalDrivers,
    (SELECT COUNT_BIG(*) FROM reporting.vw_LocalLicenseHistory WHERE LicenseStatus = 'Active') AS ActiveLocalLicenses,
    (SELECT COUNT_BIG(*) FROM dvld.Applications WHERE StatusCode = 'PENDING') AS PendingApplications,
    (SELECT COUNT_BIG(*) FROM dvld.TestAppointments t JOIN dvld.Applications a ON a.ApplicationId = t.ApplicationId
        WHERE t.AppointmentStatus = 'OPEN' AND t.ScheduledAtUtc >= SYSUTCDATETIME() AND a.StatusCode = 'PENDING') AS UpcomingTests,
    (SELECT COUNT_BIG(*) FROM dvld.DetainedLicenses WHERE ReleasedAtUtc IS NULL) AS DetainedLicenses;
GO

CREATE OR ALTER VIEW reporting.vw_ApplicationStatistics AS
SELECT a.ApplicationTypeCode, t.ApplicationTypeName, a.StatusCode, COUNT_BIG(*) AS ApplicationCount
FROM dvld.Applications a JOIN dvld.ApplicationTypes t ON t.ApplicationTypeCode = a.ApplicationTypeCode
GROUP BY a.ApplicationTypeCode, t.ApplicationTypeName, a.StatusCode;
GO

CREATE OR ALTER VIEW reporting.vw_LicenseStatistics AS
SELECT 'Local' AS LicenseKind, LicenseStatus, COUNT_BIG(*) AS LicenseCount
FROM reporting.vw_LocalLicenseHistory GROUP BY LicenseStatus
UNION ALL
SELECT 'International', LicenseStatus, COUNT_BIG(*) FROM reporting.vw_InternationalLicenseHistory GROUP BY LicenseStatus;
GO

CREATE OR ALTER VIEW reporting.vw_TestStatistics AS
SELECT TestTypeCode, TestTypeName, DisplayStatus, COUNT_BIG(*) AS TestCount
FROM reporting.vw_TestHistory
GROUP BY TestTypeCode, TestTypeName, DisplayStatus;
GO

IF DATABASE_PRINCIPAL_ID(N'dvld_report_reader') IS NULL
    CREATE ROLE dvld_report_reader AUTHORIZATION dbo;
IF DATABASE_PRINCIPAL_ID(N'dvld_operations_reader') IS NULL
    CREATE ROLE dvld_operations_reader AUTHORIZATION dbo;
IF DATABASE_PRINCIPAL_ID(N'dvld_audit_reader') IS NULL
    CREATE ROLE dvld_audit_reader AUTHORIZATION dbo;

GRANT SELECT ON OBJECT::reporting.vw_Dashboard TO dvld_report_reader;
GRANT SELECT ON OBJECT::reporting.vw_ApplicationStatistics TO dvld_report_reader;
GRANT SELECT ON OBJECT::reporting.vw_LicenseStatistics TO dvld_report_reader;
GRANT SELECT ON OBJECT::reporting.vw_TestStatistics TO dvld_report_reader;

GRANT SELECT ON OBJECT::reporting.vw_Applications TO dvld_operations_reader;
GRANT SELECT ON OBJECT::reporting.vw_TestHistory TO dvld_operations_reader;
GRANT SELECT ON OBJECT::reporting.vw_ApplicationTestProgress TO dvld_operations_reader;
GRANT SELECT ON OBJECT::reporting.vw_LocalLicenseHistory TO dvld_operations_reader;
GRANT SELECT ON OBJECT::reporting.vw_InternationalLicenseHistory TO dvld_operations_reader;
GRANT SELECT ON OBJECT::reporting.vw_DetentionHistory TO dvld_operations_reader;
GRANT SELECT ON OBJECT::reporting.vw_Drivers TO dvld_operations_reader;
GRANT SELECT ON OBJECT::reporting.vw_AuditHistory TO dvld_audit_reader;

IF NOT EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode = '004_VIEWS_ACCESS')
    INSERT dvld.SchemaMigrations (MigrationCode) VALUES ('004_VIEWS_ACCESS');
COMMIT TRANSACTION;

EXEC sys.sp_releaseapplock @Resource = N'DVLD_Portfolio.deploy', @LockOwner = 'Session';
PRINT N'004_VIEWS_ACCESS ready.';
GO
