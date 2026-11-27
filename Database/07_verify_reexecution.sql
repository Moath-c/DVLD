:ON ERROR EXIT
USE [DVLD_Portfolio];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF NOT EXISTS
(
    SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'DVLD.Portfolio.Owner'
      AND CONVERT(nvarchar(100), value) = N'DVLD Portfolio v1'
)
    THROW 51001, 'Re-execution verification requires the DVLD Portfolio project database.', 5;
IF NOT EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode = '005_DEMO')
    THROW 51002, 'Load the demo data before verifying safe re-execution.', 4;

BEGIN TRANSACTION;

-- Hold the deployment mutex before taking any row locks. The initializer takes
-- a session lock on the same resource in this synchronous SQLCMD invocation.
DECLARE @result int;
EXEC @result = sys.sp_getapplock @Resource = N'DVLD_Portfolio.deploy',
    @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 15000;
IF @result < 0 THROW 51000, 'Could not acquire the verification deployment lock.', 4;

SELECT (SELECT COUNT(*) FROM dvld.People) AS PeopleCount,
    (SELECT COUNT(*) FROM dvld.Applications) AS ApplicationCount,
    (SELECT COUNT(*) FROM dvld.AuditLogs) AS AuditCount
INTO #BeforeCounts;
SELECT MigrationCode, AppliedAtUtc INTO #BeforeMigrations FROM dvld.SchemaMigrations;

UPDATE dvld.ApplicationTypes SET DefaultFee = 93.125, CurrencyCode = 'JOD' WHERE ApplicationTypeCode = 'FIRST_LOCAL';
UPDATE dvld.SystemSettings SET OfficeName = N'Temporary re-execution verification' WHERE SettingsId = 1;
GO

:r Database/Initialize.sql
:r Database/05_demo_data.sql

IF NOT EXISTS
(
    SELECT 1 FROM dvld.ApplicationTypes
    WHERE ApplicationTypeCode = 'FIRST_LOCAL' AND DefaultFee = 93.125 AND CurrencyCode = 'JOD'
) OR NOT EXISTS
(
    SELECT 1 FROM dvld.SystemSettings
    WHERE SettingsId = 1 AND OfficeName = N'Temporary re-execution verification'
) OR EXISTS
(
    SELECT MigrationCode, AppliedAtUtc FROM #BeforeMigrations
    EXCEPT SELECT MigrationCode, AppliedAtUtc FROM dvld.SchemaMigrations
) OR (SELECT COUNT(*) FROM #BeforeMigrations) <> (SELECT COUNT(*) FROM dvld.SchemaMigrations)
OR NOT EXISTS
(
    SELECT 1 FROM #BeforeCounts WHERE PeopleCount = (SELECT COUNT(*) FROM dvld.People)
      AND ApplicationCount = (SELECT COUNT(*) FROM dvld.Applications)
      AND AuditCount = (SELECT COUNT(*) FROM dvld.AuditLogs)
)
    THROW 51999, 'Initialization or demo replay did not preserve existing data and settings.', 2;

ROLLBACK TRANSACTION;
EXEC sys.sp_releaseapplock @Resource = N'DVLD_Portfolio.deploy', @LockOwner = 'Session';
PRINT N'PASS re-execution preserved configuration, seed data, and the migration ledger; temporary edits rolled back.';
GO
