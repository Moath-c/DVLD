:ON ERROR EXIT
USE [DVLD_Portfolio];
GO
SET NOCOUNT ON;
SET XACT_ABORT OFF;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;

IF NOT EXISTS
(
    SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'DVLD.Portfolio.Owner'
      AND CONVERT(nvarchar(100), value) = N'DVLD Portfolio v1'
)
    THROW 51001, 'Verification requires the DVLD Portfolio project database.', 4;

IF (SELECT COUNT(*) FROM dvld.SchemaMigrations WHERE MigrationCode IN
    ('001_SCHEMA','002_INTEGRITY','003_REFERENCE','004_VIEWS_ACCESS','005_DEMO')) <> 5
    THROW 51002, 'Initialize the database and load the demonstration data before verification.', 3;

SELECT
    (SELECT UserId FROM dvld.Users WHERE Username = N'demo.operator') AS OperatorId,
    (SELECT PersonId FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-A') AS AriPerson,
    (SELECT PersonId FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-B') AS NoraPerson,
    (SELECT PersonId FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-C') AS JulesPerson,
    (SELECT LicenseClassId FROM dvld.LicenseClasses WHERE ClassCode = 'ORDINARY_CAR') AS CarClass,
    (SELECT LicenseClassId FROM dvld.LicenseClasses WHERE ClassCode = 'SMALL_MOTORCYCLE') AS MotorcycleClass
INTO #Fixture;

SELECT f.*, ari.DriverId AS AriDriver, aril.LicenseId AS AriLicense, noral.LicenseId AS NoraLicense,
    ariapp.ApplicationId AS AriFirstApp, av.AppointmentId AS AriPassedVision,
    ai.InternationalLicenseId AS AriInternational, x.DetentionId AS NoraDetention,
    j.ApplicationId AS PendingApp, jv.AppointmentId AS PendingVision, ca.ApplicationId AS CancelledApp
INTO #Context
FROM #Fixture f
JOIN dvld.Drivers ari ON ari.PersonId = f.AriPerson
JOIN dvld.Drivers nora ON nora.PersonId = f.NoraPerson
JOIN dvld.Licenses aril ON aril.DriverId = ari.DriverId AND aril.LicenseClassId = f.CarClass AND aril.SupersededAtUtc IS NULL
JOIN dvld.Licenses noral ON noral.DriverId = nora.DriverId AND noral.LicenseClassId = f.CarClass AND noral.SupersededAtUtc IS NULL
JOIN dvld.Applications ariapp ON ariapp.PersonId = f.AriPerson AND ariapp.ApplicationTypeCode = 'FIRST_LOCAL' AND ariapp.LicenseClassId = f.CarClass
JOIN dvld.TestAppointments av ON av.ApplicationId = ariapp.ApplicationId AND av.TestTypeCode = 'VISION' AND av.AttemptNumber = 2
JOIN dvld.InternationalLicenses ai ON ai.LocalLicenseId = aril.LicenseId AND ai.PreviousInternationalLicenseId IS NOT NULL
JOIN dvld.DetainedLicenses x ON x.LicenseId = noral.LicenseId AND x.ReleasedAtUtc IS NULL
JOIN dvld.Applications j ON j.PersonId = f.JulesPerson AND j.ApplicationTypeCode = 'FIRST_LOCAL' AND j.StatusCode = 'PENDING' AND j.LicenseClassId = f.CarClass
JOIN dvld.TestAppointments jv ON jv.ApplicationId = j.ApplicationId AND jv.TestTypeCode = 'VISION' AND jv.AppointmentStatus = 'OPEN'
JOIN dvld.People casey ON casey.NationalNumber = N'DVLD-DEMO-D'
JOIN dvld.Applications ca ON ca.PersonId = casey.PersonId AND ca.ApplicationTypeCode = 'FIRST_LOCAL' AND ca.StatusCode = 'CANCELLED';

IF (SELECT COUNT(*) FROM #Context) <> 1 OR EXISTS (SELECT 1 FROM #Context WHERE OperatorId IS NULL)
    THROW 51900, 'Verification needs the unchanged fictional fixture.', 1;

CREATE TABLE #Cases
(
    CaseId int IDENTITY PRIMARY KEY,
    CaseName nvarchar(150) NOT NULL,
    ExpectedError int NOT NULL,
    TestSql nvarchar(max) NOT NULL
);

-- Each case runs under its own transaction. The assertion runner always rolls it back.
INSERT #Cases (CaseName, ExpectedError, TestSql) VALUES
(N'All foreign keys and check constraints are enabled and trusted', 0, N'
IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE is_disabled = 1 OR is_not_trusted = 1)
   OR EXISTS (SELECT 1 FROM sys.check_constraints WHERE is_disabled = 1 OR is_not_trusted = 1)
    THROW 51900, ''Found a disabled or untrusted constraint.'', 1;
IF EXISTS (SELECT 1 FROM sys.triggers WHERE parent_class = 1 AND is_disabled = 1)
    THROW 51900, ''Found a disabled trigger.'', 1;'),
(N'Canonical seven-class catalog and service test requirements', 0, N'
IF (SELECT COUNT(*) FROM dvld.LicenseClasses) <> 7 OR EXISTS
(
    SELECT * FROM (VALUES (''SMALL_MOTORCYCLE'',18,5,15.000,''USD''), (''HEAVY_MOTORCYCLE'',21,5,30.000,''USD''),
      (''ORDINARY_CAR'',18,10,20.000,''USD''), (''COMMERCIAL_TAXI'',21,10,200.000,''USD''),
      (''AGRICULTURAL_VEHICLE'',21,10,50.000,''USD''), (''SMALL_MEDIUM_BUS'',21,10,250.000,''USD''),
      (''HEAVY_VEHICLE'',21,10,300.000,''USD'')) expected(ClassCode, MinimumAge, ValidityYears, Fee, CurrencyCode)
    EXCEPT SELECT ClassCode, MinimumAge, ValidityYears, DefaultIssueFee, CurrencyCode FROM dvld.LicenseClasses
)
    THROW 51900, ''The canonical class fixture differs from the requirements.'', 1;
IF (SELECT COUNT(*) FROM dvld.ApplicationTypeTests) <> 4 OR EXISTS
(
    SELECT * FROM (VALUES (''FIRST_LOCAL'',''VISION'',1), (''FIRST_LOCAL'',''WRITTEN'',2),
      (''FIRST_LOCAL'',''PRACTICAL'',3), (''RENEWAL'',''VISION'',1)) expected(ApplicationTypeCode,TestTypeCode,SequenceNumber)
    EXCEPT SELECT ApplicationTypeCode,TestTypeCode,SequenceNumber FROM dvld.ApplicationTypeTests
)
    THROW 51900, ''The expected test sequences are missing.'', 1;'),
(N'Demo relationship and audit integrity', 0, N'
IF NOT EXISTS
(
    SELECT 1 FROM dvld.Tests t JOIN dvld.TestAppointments a ON a.AppointmentId = t.AppointmentId
    JOIN dvld.Tests prior ON prior.AppointmentId = a.PreviousAppointmentId
    WHERE a.ApplicationId = (SELECT AriFirstApp FROM #Context) AND a.TestTypeCode = ''VISION''
        AND a.AttemptNumber = 2 AND t.Passed = 1 AND prior.Passed = 0
)
    THROW 51900, ''Demo retake relationship failed.'', 1;
IF NOT EXISTS
(
    SELECT 1 FROM reporting.vw_InternationalLicenseHistory currentIssue
    JOIN reporting.vw_InternationalLicenseHistory previousIssue
        ON previousIssue.InternationalLicenseId = currentIssue.PreviousInternationalLicenseId
    WHERE currentIssue.DriverId = (SELECT AriDriver FROM #Context)
      AND currentIssue.DriverId = previousIssue.DriverId AND currentIssue.LocalLicenseId <> previousIssue.LocalLicenseId
      AND previousIssue.ExpiresOn < currentIssue.IssuedOn
)
    THROW 51900, ''Demo international history across local issues is invalid.'', 2;
IF NOT EXISTS
(
    SELECT 1 FROM reporting.vw_DetentionHistory x JOIN dvld.Applications a ON a.ApplicationId = x.ReleaseApplicationId
    WHERE x.LicenseId = (SELECT AriLicense FROM #Context) AND x.DetentionStatus = ''Released'' AND a.StatusCode = ''COMPLETED''
)
    THROW 51900, ''The demo release is incomplete.'', 3;
IF NOT EXISTS
(
    SELECT 1 FROM reporting.vw_AuditHistory
    WHERE ActorUserId = (SELECT OperatorId FROM #Context) AND ActorName = N''demo.operator''
      AND ActionCode = ''DETAINED'' AND EntityKey = CONVERT(nvarchar(80), (SELECT NoraDetention FROM #Context))
)
    THROW 51900, ''The demo audit actor or reference is missing.'', 4;
IF EXISTS (SELECT 1 FROM dvld.UserCredentials c JOIN dvld.Users u ON u.UserId = c.UserId WHERE u.Username LIKE N''demo.%'')
    THROW 51900, ''Demo users should have no usable credential.'', 5;'),
(N'Dashboard and aggregate reports agree with operational views', 0, N'
IF NOT EXISTS
(
    SELECT 1 FROM reporting.vw_Dashboard
    WHERE TotalPeople = (SELECT COUNT_BIG(*) FROM dvld.People WHERE ArchivedAtUtc IS NULL)
      AND TotalDrivers = (SELECT COUNT_BIG(*) FROM reporting.vw_Drivers)
      AND ActiveLocalLicenses = (SELECT COUNT_BIG(*) FROM reporting.vw_LocalLicenseHistory WHERE LicenseStatus = ''Active'')
      AND PendingApplications = (SELECT COUNT_BIG(*) FROM reporting.vw_Applications WHERE StatusCode = ''PENDING'')
      AND UpcomingTests = (SELECT COUNT_BIG(*) FROM reporting.vw_TestHistory WHERE AppointmentStatus = ''OPEN'' AND ScheduledAtUtc >= SYSUTCDATETIME())
      AND DetainedLicenses = (SELECT COUNT_BIG(*) FROM reporting.vw_DetentionHistory WHERE DetentionStatus = ''Detained'')
)
    THROW 51900, ''The dashboard counts do not agree with source rows.'', 1;
IF (SELECT SUM(ApplicationCount) FROM reporting.vw_ApplicationStatistics) <> (SELECT COUNT_BIG(*) FROM dvld.Applications)
    OR (SELECT SUM(LicenseCount) FROM reporting.vw_LicenseStatistics) <>
        (SELECT COUNT_BIG(*) FROM dvld.Licenses) + (SELECT COUNT_BIG(*) FROM dvld.InternationalLicenses)
    OR (SELECT SUM(TestCount) FROM reporting.vw_TestStatistics) <> (SELECT COUNT_BIG(*) FROM dvld.TestAppointments)
    THROW 51900, ''Report totals do not match operational records.'', 2;
IF (SELECT COUNT(*) FROM reporting.vw_ApplicationTestProgress
    WHERE ApplicationId = (SELECT AriFirstApp FROM #Context) AND StageStatus = ''Passed'') <> 3
    THROW 51900, ''The first-time application should have three passed stages.'', 3;'),
(N'Currency precision and historical fee snapshots', 0, N'
IF NOT EXISTS (SELECT 1 FROM reporting.vw_DetentionHistory WHERE LicenseId = (SELECT AriLicense FROM #Context)
    AND FineAmount = CONVERT(decimal(12,3), 40.125) AND FineCurrencyCode = ''JOD'')
    THROW 51900, ''Three-decimal JOD fine was not preserved.'', 1;
DECLARE @originalFee decimal(12,3) = (SELECT ApplicationFee FROM dvld.Applications WHERE ApplicationId = (SELECT AriFirstApp FROM #Context));
UPDATE dvld.ApplicationTypes SET DefaultFee = 42.001, CurrencyCode = ''JOD'' WHERE ApplicationTypeCode = ''FIRST_LOCAL'';
IF (SELECT ApplicationFee FROM dvld.Applications WHERE ApplicationId = (SELECT AriFirstApp FROM #Context)) <> @originalFee
    OR (SELECT CurrencyCode FROM dvld.Applications WHERE ApplicationId = (SELECT AriFirstApp FROM #Context)) <> ''USD''
    THROW 51900, ''Editing reference fees changed historic amounts.'', 2;'),
(N'Duplicate national numbers are case-insensitive', 2627, N'
INSERT dvld.People (NationalNumber, FullName, BirthDate) VALUES (N''dvld-demo-a'', N''Verification record'', ''19990101'');'),
(N'Duplicate usernames are case-insensitive', 2627, N'
INSERT dvld.Users (PersonId, Username) SELECT JulesPerson, N''DEMO.OPERATOR'' FROM #Context;'),
(N'One driver per person', 2627, N'
INSERT dvld.Drivers (PersonId) SELECT AriPerson FROM #Context;'),
(N'Foreign keys reject unknown countries', 547, N'
INSERT dvld.People (NationalNumber, FullName, BirthDate, CountryCode) VALUES (N''DVLD-QA-ZZ'', N''Verification record'', ''19800101'', ''ZZ'');'),
(N'Future birth dates are rejected', 547, N'
INSERT dvld.People (NationalNumber, FullName, BirthDate)
VALUES (N''DVLD-QA-DATE'', N''Verification record'', DATEADD(day, 1, CONVERT(date, SYSUTCDATETIME())));'),
(N'Negative financial amounts are rejected', 547, N'
UPDATE dvld.ApplicationTypes SET DefaultFee = -0.001 WHERE ApplicationTypeCode = ''FIRST_LOCAL'';'),
(N'Credential storage rejects a short salt and hash', 547, N'
INSERT dvld.UserCredentials (UserId, PasswordHash, PasswordSalt, PasswordAlgorithm, AlgorithmParameters)
SELECT OperatorId, 0x01, 0x01, ''TEST'', N''{}'' FROM #Context;'),
(N'Credential parameters must contain a JSON object', 547, N'
INSERT dvld.UserCredentials (UserId, PasswordHash, PasswordSalt, PasswordAlgorithm, AlgorithmParameters)
SELECT OperatorId, CRYPT_GEN_RANDOM(32), CRYPT_GEN_RANDOM(16), ''TEST'', N''[]'' FROM #Context;'),
(N'Duplicate pending applications for the same service and class are rejected', 2601, N'
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, StatusChangedByUserId)
SELECT JulesPerson, ''FIRST_LOCAL'', CarClass, 1, ''USD'', OperatorId, OperatorId FROM #Context;'),
(N'A person can apply for a different class while another application is pending', 0, N'
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, StatusChangedByUserId)
SELECT JulesPerson, ''FIRST_LOCAL'', MotorcycleClass, 1, ''USD'', OperatorId, OperatorId FROM #Context;
IF NOT EXISTS (SELECT 1 FROM dvld.ApplicationStatusHistory WHERE ApplicationId = CONVERT(int,SCOPE_IDENTITY()) AND StatusCode = ''PENDING'')
    THROW 51900, ''No initial status history was appended.'', 1;'),
(N'Applications cannot begin completed', 51101, N'
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, StatusCode, ApplicationFee, CurrencyCode, CreatedByUserId, StatusChangedByUserId)
SELECT JulesPerson, ''FIRST_LOCAL'', MotorcycleClass, ''COMPLETED'', 1, ''USD'', OperatorId, OperatorId FROM #Context;'),
(N'Cancellation requires closing outstanding appointments', 51101, N'
UPDATE dvld.Applications SET StatusCode = ''CANCELLED'', StatusChangedAtUtc = SYSUTCDATETIME()
WHERE ApplicationId = (SELECT PendingApp FROM #Context);'),
(N'Cancellation closes appointments without deleting history', 0, N'
UPDATE dvld.TestAppointments SET AppointmentStatus = ''CANCELLED'' WHERE AppointmentId = (SELECT PendingVision FROM #Context);
UPDATE dvld.Applications SET StatusCode = ''CANCELLED'', StatusChangedAtUtc = SYSUTCDATETIME() WHERE ApplicationId = (SELECT PendingApp FROM #Context);
IF (SELECT COUNT(*) FROM dvld.ApplicationStatusHistory WHERE ApplicationId = (SELECT PendingApp FROM #Context)) <> 2
    OR NOT EXISTS (SELECT 1 FROM reporting.vw_TestHistory WHERE AppointmentId = (SELECT PendingVision FROM #Context) AND DisplayStatus = ''Cancelled'')
    THROW 51900, ''Cancellation did not preserve both histories.'', 1;'),
(N'A final application cannot be reopened', 51101, N'
UPDATE dvld.Applications SET StatusCode = ''PENDING'', StatusChangedAtUtc = SYSUTCDATETIME()
WHERE ApplicationId = (SELECT AriFirstApp FROM #Context);'),
(N'An application cannot complete without the matching artifact', 51101, N'
UPDATE dvld.TestAppointments SET AppointmentStatus = ''CANCELLED'' WHERE AppointmentId = (SELECT PendingVision FROM #Context);
UPDATE dvld.Applications SET StatusCode = ''COMPLETED'', StatusChangedAtUtc = SYSUTCDATETIME()
WHERE ApplicationId = (SELECT PendingApp FROM #Context);'),
(N'Duplicate open appointments are rejected', 2601, N'
INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, PreviousAppointmentId, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
SELECT PendingApp, ''VISION'', 2, PendingVision, DATEADD(day,1,SYSUTCDATETIME()), 1, ''USD'', OperatorId FROM #Context;'),
(N'Written cannot be scheduled before a vision pass', 51102, N'
INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
SELECT PendingApp, ''WRITTEN'', 1, DATEADD(day,1,SYSUTCDATETIME()), 1, ''USD'', OperatorId FROM #Context;'),
(N'A retake cannot point to another application''s appointment', 547, N'
INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, PreviousAppointmentId, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
SELECT CancelledApp, ''VISION'', 2, AriPassedVision, DATEADD(day,1,SYSUTCDATETIME()), 1, ''USD'', OperatorId FROM #Context;'),
(N'A passed stage cannot be retaken while the application is open', 51102, N'
DECLARE @app int, @actor int = (SELECT OperatorId FROM #Context);
DECLARE @book datetime2(3) = DATEADD(day,-4,SYSUTCDATETIME());
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT JulesPerson, ''FIRST_LOCAL'', MotorcycleClass, 1, ''USD'', @actor, @book, @actor, @book FROM #Context;
SET @app = CONVERT(int,SCOPE_IDENTITY());
INSERT dvld.LocalDrivingLicenseApplications VALUES (@app);
INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, BookedAtUtc, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
VALUES (@app, ''VISION'', 1, @book, DATEADD(day,1,@book), 1, ''USD'', @actor);
DECLARE @appointment int = CONVERT(int,SCOPE_IDENTITY());
INSERT dvld.Tests (AppointmentId, Passed, TakenAtUtc, RecordedByUserId) VALUES (@appointment, 1, DATEADD(day,1,@book), @actor);
INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, PreviousAppointmentId, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
VALUES (@app, ''VISION'', 2, @appointment, DATEADD(day,1,SYSUTCDATETIME()), 1, ''USD'', @actor);'),
(N'A test result cannot be recorded before its appointment', 51103, N'
INSERT dvld.Tests (AppointmentId, Passed, TakenAtUtc, RecordedAtUtc, RecordedByUserId)
SELECT c.PendingVision, 1, DATEADD(minute,-1,t.ScheduledAtUtc), t.ScheduledAtUtc, c.OperatorId
FROM #Context c JOIN dvld.TestAppointments t ON t.AppointmentId = c.PendingVision;'),
(N'A test can have only one result', 2627, N'
INSERT dvld.Tests (AppointmentId, Passed, TakenAtUtc, RecordedByUserId) SELECT AriPassedVision, 1, SYSUTCDATETIME(), OperatorId FROM #Context;'),
(N'First local issuance rejects missing passed tests', 51104, N'
INSERT dvld.Drivers (PersonId) SELECT JulesPerson FROM #Context;
DECLARE @driver int = CONVERT(int,SCOPE_IDENTITY());
DECLARE @today date = CONVERT(date,SYSUTCDATETIME());
INSERT dvld.Licenses (ApplicationId, DriverId, LicenseClassId, IssuedOn, ExpiresOn, IssueFee, CurrencyCode)
SELECT c.PendingApp, @driver, c.CarClass, @today, DATEADD(year,l.ValidityYears,@today), 1, ''USD''
FROM #Context c JOIN dvld.LicenseClasses l ON l.LicenseClassId = c.CarClass;'),
(N'Renewal rejects missing vision verification', 51104, N'
DECLARE @now datetime2(3) = SYSUTCDATETIME(), @today date = CONVERT(date,SYSUTCDATETIME());
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT AriPerson, ''RENEWAL'', CarClass, 1, ''USD'', OperatorId, @now, OperatorId, @now FROM #Context;
DECLARE @app int = CONVERT(int,SCOPE_IDENTITY());
UPDATE dvld.Licenses SET SupersededAtUtc = @now WHERE LicenseId = (SELECT AriLicense FROM #Context);
INSERT dvld.Licenses (ApplicationId, DriverId, LicenseClassId, PreviousLicenseId, IssuedOn, ExpiresOn, IssueFee, CurrencyCode)
SELECT @app, AriDriver, CarClass, AriLicense, @today, DATEADD(year,class.ValidityYears,old.ExpiresOn), 0, ''USD''
FROM #Context c JOIN dvld.Licenses old ON old.LicenseId = c.AriLicense JOIN dvld.LicenseClasses class ON class.LicenseClassId = c.CarClass;'),
(N'Local predecessor links stay in the same driver and class', 547, N'
DECLARE @today date = CONVERT(date,SYSUTCDATETIME());
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, StatusChangedByUserId)
SELECT AriPerson, ''DAMAGED_REPLACEMENT'', CarClass, 1, ''USD'', OperatorId, OperatorId FROM #Context;
DECLARE @app int = CONVERT(int,SCOPE_IDENTITY());
UPDATE dvld.Licenses SET SupersededAtUtc = SYSUTCDATETIME() WHERE LicenseId = (SELECT AriLicense FROM #Context);
INSERT dvld.Licenses (ApplicationId, DriverId, LicenseClassId, PreviousLicenseId, IssuedOn, ExpiresOn, IssueFee, CurrencyCode)
SELECT @app, AriDriver, CarClass, NoraLicense, @today, DATEADD(year,1,@today), 0, ''USD'' FROM #Context;'),
(N'A valid damaged replacement preserves expiry and the predecessor', 0, N'
DECLARE @now datetime2(3) = SYSUTCDATETIME(), @today date = CONVERT(date,SYSUTCDATETIME());
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT AriPerson, ''DAMAGED_REPLACEMENT'', CarClass, 1, ''USD'', OperatorId, @now, OperatorId, @now FROM #Context;
DECLARE @app int = CONVERT(int,SCOPE_IDENTITY());
UPDATE dvld.Licenses SET SupersededAtUtc = @now WHERE LicenseId = (SELECT AriLicense FROM #Context);
INSERT dvld.Licenses (ApplicationId, DriverId, LicenseClassId, PreviousLicenseId, IssuedOn, ExpiresOn, IssueFee, CurrencyCode)
SELECT @app, AriDriver, CarClass, AriLicense, @today, old.ExpiresOn, 0, ''USD''
FROM #Context c JOIN dvld.Licenses old ON old.LicenseId = c.AriLicense;
UPDATE dvld.Applications SET StatusCode = ''COMPLETED'', StatusChangedAtUtc = @now WHERE ApplicationId = @app;
IF NOT EXISTS
(
    SELECT 1 FROM reporting.vw_LocalLicenseHistory l JOIN reporting.vw_LocalLicenseHistory previous ON previous.LicenseId = l.PreviousLicenseId
    WHERE l.ApplicationId = @app AND l.LicenseStatus = ''Active'' AND previous.LicenseStatus = ''Superseded'' AND l.ExpiresOn = previous.ExpiresOn
)
    THROW 51900, ''Replacement history or validity was lost.'', 1;'),
(N'International applications require the ordinary car class', 51101, N'
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, StatusChangedByUserId)
SELECT AriPerson, ''INTERNATIONAL'', MotorcycleClass, 1, ''USD'', OperatorId, OperatorId FROM #Context;'),
(N'A detained license is ineligible for an international issue', 51105, N'
DECLARE @today date = CONVERT(date,SYSUTCDATETIME());
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, StatusChangedByUserId)
SELECT NoraPerson, ''INTERNATIONAL'', CarClass, 1, ''USD'', OperatorId, OperatorId FROM #Context;
DECLARE @app int = CONVERT(int,SCOPE_IDENTITY());
INSERT dvld.InternationalLicenses (ApplicationId, LocalLicenseId, IssuedOn, ExpiresOn)
SELECT @app, NoraLicense, @today, DATEADD(year,s.InternationalValidityYears,@today) FROM #Context CROSS JOIN dvld.SystemSettings s;'),
(N'An overlapping international issue is rejected', 51105, N'
DECLARE @issued date = DATEADD(day,-1,(SELECT i.ExpiresOn FROM dvld.InternationalLicenses i JOIN #Context c ON c.AriInternational = i.InternationalLicenseId));
DECLARE @expired date = DATEADD(year,(SELECT InternationalValidityYears FROM dvld.SystemSettings),@issued);
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT AriPerson, ''INTERNATIONAL'', CarClass, 1, ''USD'', OperatorId, @issued, OperatorId, @issued FROM #Context;
DECLARE @app int = CONVERT(int,SCOPE_IDENTITY());
INSERT dvld.InternationalLicenses (ApplicationId, LocalLicenseId, PreviousInternationalLicenseId, IssuedOn, ExpiresOn)
SELECT @app, AriLicense, AriInternational, @issued, @expired FROM #Context;'),
(N'Duplicate open detention is rejected', 2601, N'
INSERT dvld.DetainedLicenses (LicenseId, DetainedByUserId, Reason, FineAmount, FineCurrencyCode)
SELECT NoraLicense, OperatorId, N''Verification record'', 0, ''USD'' FROM #Context;'),
(N'Release fields cannot be recorded partially', 547, N'
UPDATE dvld.DetainedLicenses SET ReleasedAtUtc = SYSUTCDATETIME() WHERE DetentionId = (SELECT NoraDetention FROM #Context);'),
(N'Release requires the same applicant and class', 51106, N'
DECLARE @now datetime2(3) = SYSUTCDATETIME();
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT JulesPerson, ''RELEASE'', CarClass, 1, ''USD'', OperatorId, @now, OperatorId, @now FROM #Context;
DECLARE @app int = CONVERT(int,SCOPE_IDENTITY());
UPDATE dvld.DetainedLicenses SET ReleasedAtUtc = @now, ReleasedByUserId = (SELECT OperatorId FROM #Context), ReleaseApplicationId = @app
WHERE DetentionId = (SELECT NoraDetention FROM #Context);'),
(N'History blocks deletion of unreferenced rows and preserves audit contents', 51107, N'
DELETE FROM dvld.AuditLogs WHERE AuditLogId = (SELECT MIN(AuditLogId) FROM dvld.AuditLogs);'),
(N'Status history cannot be rewritten', 51107, N'
UPDATE dvld.ApplicationStatusHistory SET ChangedAtUtc = DATEADD(day, 1, ChangedAtUtc)
WHERE ApplicationId = (SELECT AriFirstApp FROM #Context);'),
(N'Test results cannot be overwritten', 51107, N'
UPDATE dvld.Tests SET Passed = 0 WHERE AppointmentId = (SELECT AriPassedVision FROM #Context);'),
(N'A person linked to an application cannot be hard-deleted', 547, N'
DELETE FROM dvld.People WHERE PersonId = (SELECT JulesPerson FROM #Context);'),
(N'Renewal retains a passed vision test and lost replacement retains the expiry', 0, N'
IF NOT EXISTS
(
    SELECT 1 FROM reporting.vw_LocalLicenseHistory replacement
    JOIN reporting.vw_LocalLicenseHistory renewal ON renewal.LicenseId = replacement.PreviousLicenseId
    JOIN reporting.vw_ApplicationTestProgress vision ON vision.ApplicationId = renewal.ApplicationId
    WHERE replacement.LicenseId = (SELECT AriLicense FROM #Context)
      AND replacement.IssueReasonCode = ''LOST_REPLACEMENT'' AND replacement.ExpiresOn = renewal.ExpiresOn
      AND renewal.IssueReasonCode = ''RENEWAL'' AND vision.TestTypeCode = ''VISION'' AND vision.StageStatus = ''Passed''
)
    THROW 51900, ''The seeded renewal or lost replacement history is incomplete.'', 1;'),
(N'Valid release restores the local license and preserves the detention', 0, N'
DECLARE @now datetime2(3) = SYSUTCDATETIME();
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode, CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT NoraPerson, ''RELEASE'', CarClass, 1, ''USD'', OperatorId, @now, OperatorId, @now FROM #Context;
DECLARE @app int = CONVERT(int,SCOPE_IDENTITY());
UPDATE dvld.DetainedLicenses SET ReleasedAtUtc = @now, ReleasedByUserId = (SELECT OperatorId FROM #Context), ReleaseApplicationId = @app
WHERE DetentionId = (SELECT NoraDetention FROM #Context);
UPDATE dvld.Applications SET StatusCode = ''COMPLETED'', StatusChangedAtUtc = @now WHERE ApplicationId = @app;
IF NOT EXISTS (SELECT 1 FROM reporting.vw_LocalLicenseHistory WHERE LicenseId = (SELECT NoraLicense FROM #Context) AND LicenseStatus = ''Active'')
    OR NOT EXISTS (SELECT 1 FROM reporting.vw_DetentionHistory WHERE DetentionId = (SELECT NoraDetention FROM #Context)
        AND DetentionStatus = ''Released'' AND ReleaseApplicationId = @app AND FineAmount = 25)
    THROW 51900, ''Release lost its audit details or did not restore the license.'', 1;'),
(N'Cancelled appointments can be rebooked without losing the prior attempt', 0, N'
UPDATE dvld.TestAppointments SET AppointmentStatus = ''CANCELLED'' WHERE AppointmentId = (SELECT PendingVision FROM #Context);
INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, PreviousAppointmentId, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
SELECT PendingApp, ''VISION'', 2, PendingVision, DATEADD(day,1,SYSUTCDATETIME()), 1, ''USD'', OperatorId FROM #Context;
IF NOT EXISTS
(
    SELECT 1 FROM reporting.vw_TestHistory currentAttempt
    JOIN reporting.vw_TestHistory previous ON previous.AppointmentId = currentAttempt.PreviousAppointmentId
    WHERE currentAttempt.AppointmentId = CONVERT(int,SCOPE_IDENTITY()) AND currentAttempt.DisplayStatus = ''Scheduled''
      AND previous.DisplayStatus = ''Cancelled''
)
    THROW 51900, ''Rebooking should retain the closed appointment.'', 1;'),
(N'Reporting role reads aggregates without access to audit or credentials', 0, N'
CREATE USER dvld_verification_report WITHOUT LOGIN;
ALTER ROLE dvld_report_reader ADD MEMBER dvld_verification_report;
EXECUTE AS USER = ''dvld_verification_report'';
BEGIN TRY
    DECLARE @count bigint = (SELECT TotalDrivers FROM reporting.vw_Dashboard);
    IF @count IS NULL OR COALESCE(HAS_PERMS_BY_NAME(''reporting.vw_AuditHistory'',''OBJECT'',''SELECT''),0) <> 0
       OR COALESCE(HAS_PERMS_BY_NAME(''dvld.UserCredentials'',''OBJECT'',''SELECT''),0) <> 0
       OR COALESCE(HAS_PERMS_BY_NAME(''dvld.People'',''OBJECT'',''UPDATE''),0) <> 0
        THROW 51900, ''The reporting principal has unexpected permissions.'', 1;
END TRY
BEGIN CATCH
    REVERT;
    THROW;
END CATCH;
REVERT;'),
(N'Failed operations rolled back without removing demo licenses or holds', 0, N'
IF NOT EXISTS (SELECT 1 FROM reporting.vw_LocalLicenseHistory WHERE LicenseId = (SELECT AriLicense FROM #Context) AND LicenseStatus = ''Active'')
    OR NOT EXISTS (SELECT 1 FROM reporting.vw_DetentionHistory WHERE DetentionId = (SELECT NoraDetention FROM #Context) AND DetentionStatus = ''Detained'')
    OR EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N''dvld_verification_report'')
    THROW 51900, ''A negative operation leaked changes.'', 1;');
DECLARE @i int = 1, @name nvarchar(150), @expected int, @sql nvarchar(max),
    @actual int, @detail nvarchar(2048), @failures int = 0, @caseCount int = (SELECT COUNT(*) FROM #Cases);

WHILE @i <= @caseCount
BEGIN
    SELECT @name = CaseName, @expected = ExpectedError, @sql = TestSql FROM #Cases WHERE CaseId = @i;
    SELECT @actual = 0, @detail = N'';
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC sys.sp_executesql @sql;
        ROLLBACK TRANSACTION;
    END TRY
    BEGIN CATCH
        SELECT @actual = ERROR_NUMBER(), @detail = ERROR_MESSAGE();
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    END CATCH;

    IF @actual = @expected
        PRINT CONCAT(N'PASS ', @i, N'  ', @name);
    ELSE
    BEGIN
        PRINT CONCAT(N'FAIL ', @i, N'  ', @name, N' (expected ', @expected, N', got ', @actual, N') ', @detail);
        SET @failures += 1;
    END;
    SET @i += 1;
END;

PRINT CONCAT(@caseCount - @failures, N' passed; ', @failures, N' failed.');
IF @failures <> 0 THROW 51999, 'Database verification failed.', 1;
GO
