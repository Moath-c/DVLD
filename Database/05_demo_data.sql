:ON ERROR EXIT
USE [DVLD_Portfolio];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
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
    THROW 51001, 'Demo data requires the DVLD Portfolio project database.', 3;

BEGIN TRANSACTION;
DECLARE @lockResult int;
EXEC @lockResult = sys.sp_getapplock @Resource = N'DVLD_Portfolio.deploy',
    @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
IF @lockResult < 0
    THROW 51000, 'Could not acquire the demo data deployment lock.', 3;

IF NOT EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode = '004_VIEWS_ACCESS')
    THROW 51002, 'Initialize the database before loading fictional demo data.', 2;

IF EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode = '005_DEMO')
BEGIN
    COMMIT TRANSACTION;
    PRINT N'005_DEMO already applied; existing demonstration records were preserved.';
    RETURN;
END;

DECLARE @today date = CONVERT(date, SYSUTCDATETIME());
DECLARE @car smallint = (SELECT LicenseClassId FROM dvld.LicenseClasses WHERE ClassCode = 'ORDINARY_CAR');
DECLARE @motorcycle smallint = (SELECT LicenseClassId FROM dvld.LicenseClasses WHERE ClassCode = 'SMALL_MOTORCYCLE');

INSERT dvld.People (NationalNumber, FullName, BirthDate, CountryCode, Phone, Email, MailingAddress) VALUES
    (N'DVLD-DEMO-OP', N'Taylor Example', '19820115', 'US', N'555-0100', N'taylor@example.test', N'Fictional Service Office'),
    (N'DVLD-DEMO-EX', N'Riley Example', '19850817', 'CA', N'555-0101', N'riley@example.test', N'Fictional Exam Centre'),
    (N'DVLD-DEMO-A', N'Ari Example', '19890304', 'JO', N'555-0102', N'ari@example.test', N'Cedar Demo District'),
    (N'DVLD-DEMO-B', N'Nora Example', '19871012', 'GB', N'555-0103', N'nora@example.test', N'Hill Demo District'),
    (N'DVLD-DEMO-C', N'Jules Example', '19960520', 'US', N'555-0104', N'jules@example.test', N'River Demo District'),
    (N'DVLD-DEMO-D', N'Casey Example', '19940209', 'JO', NULL, N'casey@example.test', NULL);

INSERT dvld.Users (PersonId, Username, IsActive)
SELECT PersonId, N'demo.operator', 1 FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-OP';
DECLARE @operator int = CONVERT(int, SCOPE_IDENTITY());

INSERT dvld.Users (PersonId, Username, IsActive)
SELECT PersonId, N'demo.examiner', 0 FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-EX';
DECLARE @examiner int = CONVERT(int, SCOPE_IDENTITY());

INSERT dvld.UserRoles (UserId, RoleId)
SELECT @operator, RoleId FROM dvld.Roles WHERE RoleCode IN ('ADMINISTRATOR','SERVICE_CLERK')
UNION ALL
SELECT @examiner, RoleId FROM dvld.Roles WHERE RoleCode = 'EXAMINER';

DECLARE @ari int = (SELECT PersonId FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-A');
DECLARE @nora int = (SELECT PersonId FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-B');
DECLARE @jules int = (SELECT PersonId FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-C');
DECLARE @casey int = (SELECT PersonId FROM dvld.People WHERE NationalNumber = N'DVLD-DEMO-D');

DECLARE @firstApplications table (PersonId int PRIMARY KEY, ApplicationId int NOT NULL, CreatedAtUtc datetime2(3) NOT NULL);
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    Notes, CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
OUTPUT inserted.PersonId, inserted.ApplicationId, inserted.CreatedAtUtc INTO @firstApplications
SELECT person.PersonId, service.ApplicationTypeCode, @car, service.DefaultFee, service.CurrencyCode,
    N'Fictional first-time application', @operator, person.AppliedAt, @operator, person.AppliedAt
FROM (VALUES (@ari, CONVERT(datetime2(3), DATEADD(year,-4,@today))), (@nora, CONVERT(datetime2(3), DATEADD(year,-2,@today)))) person(PersonId, AppliedAt)
CROSS JOIN dvld.ApplicationTypes service
WHERE service.ApplicationTypeCode = 'FIRST_LOCAL';

INSERT dvld.LocalDrivingLicenseApplications (ApplicationId) SELECT ApplicationId FROM @firstApplications;

DECLARE @testPlan table (PlanId int IDENTITY PRIMARY KEY, ApplicationId int, ArrangedAt datetime2(3),
    TestTypeCode varchar(16), AttemptNumber smallint, Passed bit);
INSERT @testPlan (ApplicationId, ArrangedAt, TestTypeCode, AttemptNumber, Passed)
SELECT a.ApplicationId, DATEADD(day, test.DayOffset, a.CreatedAtUtc), test.TestTypeCode, test.AttemptNumber, test.Passed
FROM @firstApplications a
CROSS JOIN (VALUES
    (1, 'VISION', 1, 0), (2, 'VISION', 2, 1), (3, 'WRITTEN', 1, 1), (4, 'PRACTICAL', 1, 1)
) test(DayOffset, TestTypeCode, AttemptNumber, Passed)
ORDER BY a.PersonId, test.DayOffset OFFSET 0 ROWS;

DECLARE @i int = 1, @app int, @book datetime2(3), @type varchar(16), @attempt smallint, @passed bit,
    @previous int, @appointment int;
WHILE @i <= (SELECT COUNT(*) FROM @testPlan)
BEGIN
    SELECT @app = ApplicationId, @book = ArrangedAt, @type = TestTypeCode, @attempt = AttemptNumber, @passed = Passed
    FROM @testPlan WHERE PlanId = @i;

    SET @previous = (SELECT AppointmentId FROM dvld.TestAppointments
        WHERE ApplicationId = @app AND TestTypeCode = @type AND AttemptNumber = @attempt - 1);

    INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, PreviousAppointmentId, BookedAtUtc, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
    SELECT @app, TestTypeCode, @attempt, @previous, @book, DATEADD(hour, 9, @book), DefaultFee, CurrencyCode, @operator
    FROM dvld.TestTypes WHERE TestTypeCode = @type;
    SET @appointment = CONVERT(int, SCOPE_IDENTITY());

    INSERT dvld.Tests (AppointmentId, Passed, TakenAtUtc, RecordedAtUtc, RecordedByUserId, ResultNotes)
    VALUES (@appointment, @passed, DATEADD(hour, 9, @book), DATEADD(hour, 10, @book), @examiner, N'Fictional test outcome');
    SET @i += 1;
END;

INSERT dvld.Drivers (PersonId, RegisteredAtUtc)
SELECT PersonId, DATEADD(day, 5, CreatedAtUtc) FROM @firstApplications;

INSERT dvld.Licenses (ApplicationId, DriverId, LicenseClassId, IssuedOn, ExpiresOn, IssueFee, CurrencyCode)
SELECT a.ApplicationId, d.DriverId, c.LicenseClassId, DATEADD(day,5,a.CreatedAtUtc),
    DATEADD(year,c.ValidityYears,DATEADD(day,5,a.CreatedAtUtc)), c.DefaultIssueFee, c.CurrencyCode
FROM @firstApplications a
JOIN dvld.Drivers d ON d.PersonId = a.PersonId
JOIN dvld.LicenseClasses c ON c.LicenseClassId = @car;

UPDATE a SET StatusCode = 'COMPLETED', StatusChangedAtUtc = DATEADD(day, 5, demo.CreatedAtUtc)
FROM dvld.Applications a JOIN @firstApplications demo ON demo.ApplicationId = a.ApplicationId;

DECLARE @ariDriver int = (SELECT DriverId FROM dvld.Drivers WHERE PersonId = @ari);
DECLARE @noraLicense int = (SELECT l.LicenseId FROM dvld.Licenses l JOIN dvld.Drivers d ON d.DriverId = l.DriverId WHERE d.PersonId = @nora);
DECLARE @ariFirst int = (SELECT LicenseId FROM dvld.Licenses WHERE DriverId = @ariDriver);
DECLARE @ariInitialExpiry date = (SELECT ExpiresOn FROM dvld.Licenses WHERE LicenseId = @ariFirst);
DECLARE @carYears tinyint = (SELECT ValidityYears FROM dvld.LicenseClasses WHERE LicenseClassId = @car);
DECLARE @internationalYears tinyint = (SELECT InternationalValidityYears FROM dvld.SystemSettings WHERE SettingsId = 1);

DECLARE @foreignDate date = DATEADD(year, -3, @today);
DECLARE @foreignExpiry date = DATEADD(year, @internationalYears, @foreignDate);
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT @ari, ApplicationTypeCode, @car, DefaultFee, CurrencyCode, @operator, @foreignDate, @operator, @foreignDate
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'INTERNATIONAL';
SET @app = CONVERT(int, SCOPE_IDENTITY());

INSERT dvld.InternationalLicenses (ApplicationId, LocalLicenseId, IssuedOn, ExpiresOn)
VALUES (@app, @ariFirst, @foreignDate, CASE WHEN @foreignExpiry < @ariInitialExpiry THEN @foreignExpiry ELSE @ariInitialExpiry END);
DECLARE @firstInternational int = CONVERT(int, SCOPE_IDENTITY());
UPDATE dvld.Applications SET StatusCode = 'COMPLETED', StatusChangedAtUtc = @foreignDate WHERE ApplicationId = @app;

DECLARE @renewedOn date = DATEADD(year, -1, @today);
SET @book = DATEADD(day, -4, CONVERT(datetime2(3), @renewedOn));
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT @ari, ApplicationTypeCode, @car, DefaultFee, CurrencyCode, @operator, @book, @operator, @book
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'RENEWAL';
SET @app = CONVERT(int, SCOPE_IDENTITY());

INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, BookedAtUtc, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
SELECT @app, TestTypeCode, 1, @book, DATEADD(day, 1, @book), DefaultFee, CurrencyCode, @operator
FROM dvld.TestTypes WHERE TestTypeCode = 'VISION';
SET @appointment = CONVERT(int, SCOPE_IDENTITY());
INSERT dvld.Tests (AppointmentId, Passed, TakenAtUtc, RecordedAtUtc, RecordedByUserId)
VALUES (@appointment, 1, DATEADD(day,1,@book), DATEADD(day,1,@book), @examiner);

DECLARE @renewedExpiry date = DATEADD(year,@carYears,CASE WHEN @ariInitialExpiry > @renewedOn THEN @ariInitialExpiry ELSE @renewedOn END);
UPDATE dvld.Licenses SET SupersededAtUtc = @renewedOn WHERE LicenseId = @ariFirst;
INSERT dvld.Licenses (ApplicationId, DriverId, LicenseClassId, PreviousLicenseId, IssuedOn, ExpiresOn, IssueFee, CurrencyCode)
SELECT @app, @ariDriver, @car, @ariFirst, @renewedOn, @renewedExpiry, 0, CurrencyCode
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'RENEWAL';
DECLARE @renewedLicense int = CONVERT(int, SCOPE_IDENTITY());
UPDATE dvld.Applications SET StatusCode = 'COMPLETED', StatusChangedAtUtc = @renewedOn WHERE ApplicationId = @app;

DECLARE @replacementOn date = DATEADD(month, -6, @today);
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT @ari, ApplicationTypeCode, @car, DefaultFee, CurrencyCode, @operator, @replacementOn, @operator, @replacementOn
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'LOST_REPLACEMENT';
SET @app = CONVERT(int, SCOPE_IDENTITY());

UPDATE dvld.Licenses SET SupersededAtUtc = @replacementOn WHERE LicenseId = @renewedLicense;
INSERT dvld.Licenses (ApplicationId, DriverId, LicenseClassId, PreviousLicenseId, IssuedOn, ExpiresOn, IssueFee, CurrencyCode)
SELECT @app, @ariDriver, @car, @renewedLicense, @replacementOn, @renewedExpiry, 0, CurrencyCode
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'LOST_REPLACEMENT';
DECLARE @ariCurrent int = CONVERT(int, SCOPE_IDENTITY());
UPDATE dvld.Applications SET StatusCode = 'COMPLETED', StatusChangedAtUtc = @replacementOn WHERE ApplicationId = @app;

SET @foreignDate = DATEADD(day, -30, @today);
SET @foreignExpiry = DATEADD(year, @internationalYears, @foreignDate);
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT @ari, ApplicationTypeCode, @car, DefaultFee, CurrencyCode, @operator, @foreignDate, @operator, @foreignDate
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'INTERNATIONAL';
SET @app = CONVERT(int, SCOPE_IDENTITY());

INSERT dvld.InternationalLicenses (ApplicationId, LocalLicenseId, PreviousInternationalLicenseId, IssuedOn, ExpiresOn)
VALUES (@app, @ariCurrent, @firstInternational, @foreignDate, CASE WHEN @foreignExpiry < @renewedExpiry THEN @foreignExpiry ELSE @renewedExpiry END);
DECLARE @currentInternational int = CONVERT(int, SCOPE_IDENTITY());
UPDATE dvld.Applications SET StatusCode = 'COMPLETED', StatusChangedAtUtc = @foreignDate WHERE ApplicationId = @app;

INSERT dvld.DetainedLicenses (LicenseId, DetainedAtUtc, DetainedByUserId, Reason, FineAmount, FineCurrencyCode)
VALUES (@ariCurrent, DATEADD(day,-20,@today), @operator, N'Fictional administrative review', 40.125, 'JOD');
DECLARE @releasedDetention int = CONVERT(int, SCOPE_IDENTITY());

DECLARE @releasedAt datetime2(3) = DATEADD(day, -19, CONVERT(datetime2(3), @today));
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT @ari, ApplicationTypeCode, @car, DefaultFee, CurrencyCode, @operator, @releasedAt, @operator, @releasedAt
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'RELEASE';
SET @app = CONVERT(int, SCOPE_IDENTITY());

UPDATE dvld.DetainedLicenses SET ReleasedAtUtc = @releasedAt, ReleasedByUserId = @operator, ReleaseApplicationId = @app
WHERE DetentionId = @releasedDetention;
UPDATE dvld.Applications SET StatusCode = 'COMPLETED', StatusChangedAtUtc = @releasedAt WHERE ApplicationId = @app;

INSERT dvld.DetainedLicenses (LicenseId, DetainedAtUtc, DetainedByUserId, Reason, FineAmount, FineCurrencyCode)
VALUES (@noraLicense, DATEADD(day,-2,@today), @operator, N'Fictional open hold', 25.000, 'USD');
DECLARE @openDetention int = CONVERT(int, SCOPE_IDENTITY());

SET @book = DATEADD(day, -1, CONVERT(datetime2(3), @today));
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT @jules, ApplicationTypeCode, @car, DefaultFee, CurrencyCode, @operator, @book, @operator, @book
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'FIRST_LOCAL';
DECLARE @pendingApp int = CONVERT(int, SCOPE_IDENTITY());

INSERT dvld.LocalDrivingLicenseApplications (ApplicationId) VALUES (@pendingApp);
INSERT dvld.TestAppointments (ApplicationId, TestTypeCode, AttemptNumber, BookedAtUtc, ScheduledAtUtc, TestFee, CurrencyCode, BookedByUserId)
SELECT @pendingApp, TestTypeCode, 1, @book, DATEADD(day,4,@book), DefaultFee, CurrencyCode, @operator
FROM dvld.TestTypes WHERE TestTypeCode = 'VISION';

SET @book = DATEADD(day, -7, CONVERT(datetime2(3), @today));
INSERT dvld.Applications (PersonId, ApplicationTypeCode, LicenseClassId, ApplicationFee, CurrencyCode,
    CreatedByUserId, CreatedAtUtc, StatusChangedByUserId, StatusChangedAtUtc)
SELECT @casey, ApplicationTypeCode, @motorcycle, DefaultFee, CurrencyCode, @operator, @book, @operator, @book
FROM dvld.ApplicationTypes WHERE ApplicationTypeCode = 'FIRST_LOCAL';
DECLARE @cancelledApp int = CONVERT(int, SCOPE_IDENTITY());
INSERT dvld.LocalDrivingLicenseApplications (ApplicationId) VALUES (@cancelledApp);
UPDATE dvld.Applications SET StatusCode = 'CANCELLED', StatusChangedAtUtc = DATEADD(day,1,@book)
WHERE ApplicationId = @cancelledApp;

INSERT dvld.AuditLogs (OccurredAtUtc, ActorUserId, ActorName, ActionCode, EntityType, EntityKey, Details) VALUES
    (@foreignDate, @operator, N'demo.operator', 'ISSUED', 'INTERNATIONAL_LICENSE', CONVERT(nvarchar(80), @currentInternational), N'Fictional international issue'),
    (@releasedAt, @operator, N'demo.operator', 'RELEASED', 'DETENTION', CONVERT(nvarchar(80), @releasedDetention), N'Fictional release'),
    (DATEADD(day,-2,@today), @operator, N'demo.operator', 'DETAINED', 'DETENTION', CONVERT(nvarchar(80), @openDetention), N'Fictional hold'),
    (DATEADD(day,-1,@today), @operator, N'demo.operator', 'CREATED', 'APPLICATION', CONVERT(nvarchar(80), @pendingApp), N'Fictional first-time application');

INSERT dvld.SchemaMigrations (MigrationCode) VALUES ('005_DEMO');
COMMIT TRANSACTION;
PRINT N'005_DEMO applied; no credential records were created.';
GO
