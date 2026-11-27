-- Keep the filtered-index SET options on all Phase 3 write connections.
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;

IF DB_NAME() <> N'DVLD_Portfolio' OR
   APPLOCK_MODE('public', N'DVLD_Portfolio.deploy', 'Session') <> 'Exclusive'
    THROW 51001, 'Run this stage through Database/Initialize.sql.', 2;

BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode = '002_INTEGRITY')
BEGIN
    CREATE INDEX IX_People_Name ON dvld.People(FullName, PersonId);
    CREATE INDEX IX_Applications_Person ON dvld.Applications(PersonId, CreatedAtUtc DESC, ApplicationId DESC)
        INCLUDE (ApplicationTypeCode, LicenseClassId, StatusCode);
    CREATE INDEX IX_Applications_Status ON dvld.Applications(StatusCode, CreatedAtUtc DESC, ApplicationId DESC)
        INCLUDE (PersonId, ApplicationTypeCode, LicenseClassId);
    CREATE UNIQUE INDEX UX_Applications_Pending ON dvld.Applications(PersonId, ApplicationTypeCode, LicenseClassId)
        WHERE StatusCode = 'PENDING';
    CREATE UNIQUE INDEX UX_TestAppointments_Open ON dvld.TestAppointments(ApplicationId, TestTypeCode)
        WHERE AppointmentStatus = 'OPEN';
    CREATE UNIQUE INDEX UX_TestAppointments_Successor ON dvld.TestAppointments(PreviousAppointmentId)
        WHERE PreviousAppointmentId IS NOT NULL;
    CREATE INDEX IX_TestAppointments_Scheduled ON dvld.TestAppointments(ScheduledAtUtc, AppointmentId)
        INCLUDE (ApplicationId, TestTypeCode) WHERE AppointmentStatus = 'OPEN';
    CREATE UNIQUE INDEX UX_Licenses_Current ON dvld.Licenses(DriverId, LicenseClassId) WHERE SupersededAtUtc IS NULL;
    CREATE UNIQUE INDEX UX_Licenses_First ON dvld.Licenses(DriverId, LicenseClassId) WHERE PreviousLicenseId IS NULL;
    CREATE UNIQUE INDEX UX_Licenses_Successor ON dvld.Licenses(PreviousLicenseId) WHERE PreviousLicenseId IS NOT NULL;
    CREATE INDEX IX_Licenses_DriverHistory ON dvld.Licenses(DriverId, IssuedOn DESC, LicenseId DESC)
        INCLUDE (LicenseClassId, ExpiresOn, SupersededAtUtc);
    CREATE INDEX IX_InternationalLicenses_Local ON dvld.InternationalLicenses(LocalLicenseId, IssuedOn DESC)
        INCLUDE (ExpiresOn, PreviousInternationalLicenseId);
    CREATE UNIQUE INDEX UX_InternationalLicenses_Successor ON dvld.InternationalLicenses(PreviousInternationalLicenseId)
        WHERE PreviousInternationalLicenseId IS NOT NULL;
    CREATE INDEX IX_DetainedLicenses_History ON dvld.DetainedLicenses(LicenseId, DetainedAtUtc DESC)
        INCLUDE (ReleasedAtUtc, FineAmount, FineCurrencyCode);
    CREATE UNIQUE INDEX UX_DetainedLicenses_Open ON dvld.DetainedLicenses(LicenseId)
        INCLUDE (ReleasedAtUtc) WHERE ReleasedAtUtc IS NULL;
    CREATE UNIQUE INDEX UX_DetainedLicenses_ReleaseApplication ON dvld.DetainedLicenses(ReleaseApplicationId)
        WHERE ReleaseApplicationId IS NOT NULL;
    CREATE INDEX IX_AuditLogs_Recent ON dvld.AuditLogs(OccurredAtUtc DESC, AuditLogId DESC)
        INCLUDE (ActorName, ActionCode, EntityType, EntityKey);
    CREATE INDEX IX_AuditLogs_Entity ON dvld.AuditLogs(EntityType, EntityKey, OccurredAtUtc DESC);

    INSERT dvld.SchemaMigrations(MigrationCode) VALUES ('002_INTEGRITY');
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_Applications_ValidateHistory
ON dvld.Applications AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS (SELECT 1 FROM inserted i WHERE i.ApplicationId = d.ApplicationId))
        THROW 51107, 'Application history cannot be deleted.', 1;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        LEFT JOIN deleted d ON d.ApplicationId = i.ApplicationId
        JOIN dvld.ApplicationTypes t ON t.ApplicationTypeCode = i.ApplicationTypeCode
        JOIN dvld.LicenseClasses c ON c.LicenseClassId = i.LicenseClassId
        JOIN dvld.People p ON p.PersonId = i.PersonId
        WHERE d.ApplicationId IS NULL AND
            (i.StatusCode <> 'PENDING' OR i.CreatedByUserId <> i.StatusChangedByUserId
             OR t.IsActive = 0 OR c.IsActive = 0 OR p.ArchivedAtUtc IS NOT NULL
             OR (i.ApplicationTypeCode = 'INTERNATIONAL' AND c.ClassCode <> 'ORDINARY_CAR'))
    )
        THROW 51101, 'An application starts pending with an eligible applicant, service and class.', 1;

    IF EXISTS
    (
        SELECT 1 FROM inserted i JOIN deleted d ON d.ApplicationId = i.ApplicationId
        WHERE EXISTS
        (
            SELECT i.PersonId, i.ApplicationTypeCode, i.LicenseClassId, i.ApplicationFee, i.CurrencyCode, i.CreatedAtUtc, i.CreatedByUserId
            EXCEPT
            SELECT d.PersonId, d.ApplicationTypeCode, d.LicenseClassId, d.ApplicationFee, d.CurrencyCode, d.CreatedAtUtc, d.CreatedByUserId
        )
        OR (i.StatusCode = d.StatusCode AND
            (i.StatusChangedAtUtc <> d.StatusChangedAtUtc OR i.StatusChangedByUserId <> d.StatusChangedByUserId))
        OR (i.StatusCode <> d.StatusCode AND
            (d.StatusCode <> 'PENDING' OR i.StatusChangedAtUtc < d.StatusChangedAtUtc))
        OR (d.StatusCode <> 'PENDING' AND EXISTS (SELECT i.Notes EXCEPT SELECT d.Notes))
    )
        THROW 51101, 'Application identity, historical fees and final states are immutable.', 2;

    IF EXISTS
    (
        SELECT 1 FROM inserted i JOIN deleted d ON d.ApplicationId = i.ApplicationId
        WHERE i.StatusCode <> d.StatusCode AND EXISTS
        (
            SELECT 1 FROM dvld.TestAppointments a
            WHERE a.ApplicationId = i.ApplicationId AND a.AppointmentStatus = 'OPEN'
        )
    )
        THROW 51101, 'Close open appointments before finalizing an application.', 3;

    IF EXISTS
    (
        SELECT 1 FROM inserted i JOIN deleted d ON d.ApplicationId = i.ApplicationId
        WHERE i.StatusCode = 'COMPLETED' AND d.StatusCode = 'PENDING' AND
            NOT EXISTS (SELECT 1 FROM dvld.Licenses l WHERE l.ApplicationId = i.ApplicationId) AND
            NOT EXISTS (SELECT 1 FROM dvld.InternationalLicenses l WHERE l.ApplicationId = i.ApplicationId) AND
            NOT EXISTS (SELECT 1 FROM dvld.DetainedLicenses l WHERE l.ReleaseApplicationId = i.ApplicationId)
    )
        THROW 51101, 'Completion requires the license or release for this application.', 4;

    IF EXISTS
    (
        SELECT 1 FROM inserted i JOIN deleted d ON d.ApplicationId = i.ApplicationId
        WHERE i.StatusCode = 'CANCELLED' AND d.StatusCode = 'PENDING'
          AND (EXISTS (SELECT 1 FROM dvld.Licenses l WHERE l.ApplicationId = i.ApplicationId)
            OR EXISTS (SELECT 1 FROM dvld.InternationalLicenses l WHERE l.ApplicationId = i.ApplicationId)
            OR EXISTS (SELECT 1 FROM dvld.DetainedLicenses l WHERE l.ReleaseApplicationId = i.ApplicationId))
    )
        THROW 51101, 'An application with an issued license or release cannot be cancelled.', 5;

    INSERT dvld.ApplicationStatusHistory (ApplicationId, StatusCode, ChangedAtUtc, ChangedByUserId)
    SELECT i.ApplicationId, i.StatusCode, i.StatusChangedAtUtc, i.StatusChangedByUserId
    FROM inserted i LEFT JOIN deleted d ON d.ApplicationId = i.ApplicationId
    WHERE d.ApplicationId IS NULL OR i.StatusCode <> d.StatusCode;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_ApplicationStatusHistory_AppendOnly
ON dvld.ApplicationStatusHistory AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted) OR
       (EXISTS (SELECT 1 FROM inserted) AND TRIGGER_NESTLEVEL(OBJECT_ID(N'dvld.TR_Applications_ValidateHistory'), 'AFTER', 'DML') = 0)
        THROW 51107, 'Only the application transition may append status history.', 2;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_LocalDrivingLicenseApplications_Validate
ON dvld.LocalDrivingLicenseApplications AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
        THROW 51107, 'Local driving license applications cannot be rewritten or deleted.', 3;

    IF EXISTS
    (
        SELECT 1 FROM inserted i JOIN dvld.Applications a ON a.ApplicationId = i.ApplicationId
        WHERE a.ApplicationTypeCode <> 'FIRST_LOCAL' OR a.StatusCode <> 'PENDING'
    )
        THROW 51108, 'The local driving subtype is only available for a pending first issuance.', 1;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_TestAppointments_Validate
ON dvld.TestAppointments AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS (SELECT 1 FROM inserted i WHERE i.AppointmentId = d.AppointmentId))
        THROW 51107, 'Appointment history cannot be deleted.', 4;

    DECLARE @lock int;
    SELECT @lock = a.ApplicationId
    FROM dvld.Applications a WITH (UPDLOCK, HOLDLOCK)
    JOIN (SELECT DISTINCT ApplicationId FROM inserted) i ON i.ApplicationId = a.ApplicationId;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        LEFT JOIN deleted d ON d.AppointmentId = i.AppointmentId
        JOIN dvld.Applications a ON a.ApplicationId = i.ApplicationId
        WHERE a.StatusCode <> 'PENDING'
            OR (d.AppointmentId IS NULL AND (i.AppointmentStatus <> 'OPEN' OR i.BookedAtUtc < a.CreatedAtUtc))
            OR (d.AppointmentId IS NOT NULL AND
                (d.AppointmentStatus <> 'OPEN' OR
                 (i.AppointmentStatus = 'RECORDED' AND NOT EXISTS (SELECT 1 FROM dvld.Tests t WHERE t.AppointmentId = i.AppointmentId)) OR
                 EXISTS
                 (
                     SELECT i.ApplicationId, i.TestTypeCode, i.AttemptNumber, i.PreviousAppointmentId, i.BookedAtUtc,
                         i.ScheduledAtUtc, i.TestFee, i.CurrencyCode, i.BookedByUserId, i.Notes
                     EXCEPT
                     SELECT d.ApplicationId, d.TestTypeCode, d.AttemptNumber, d.PreviousAppointmentId, d.BookedAtUtc,
                         d.ScheduledAtUtc, d.TestFee, d.CurrencyCode, d.BookedByUserId, d.Notes
                 )))
    )
        THROW 51102, 'Appointments start open on a pending application and only an open appointment may be closed.', 1;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        LEFT JOIN deleted d ON d.AppointmentId = i.AppointmentId
        JOIN dvld.Applications a ON a.ApplicationId = i.ApplicationId
        LEFT JOIN dvld.ApplicationTypeTests step
            ON step.ApplicationTypeCode = a.ApplicationTypeCode AND step.TestTypeCode = i.TestTypeCode
        WHERE d.AppointmentId IS NULL AND
            (step.TestTypeCode IS NULL
             OR (a.ApplicationTypeCode = 'FIRST_LOCAL' AND NOT EXISTS
                 (SELECT 1 FROM dvld.LocalDrivingLicenseApplications l WHERE l.ApplicationId = a.ApplicationId))
             OR EXISTS
             (
                 SELECT 1 FROM dvld.ApplicationTypeTests required
                 WHERE required.ApplicationTypeCode = a.ApplicationTypeCode AND required.SequenceNumber < step.SequenceNumber
                   AND NOT EXISTS
                   (
                       SELECT 1 FROM dvld.TestAppointments previous
                       JOIN dvld.Tests result ON result.AppointmentId = previous.AppointmentId
                       WHERE previous.ApplicationId = i.ApplicationId AND previous.TestTypeCode = required.TestTypeCode
                         AND result.Passed = 1 AND result.RecordedAtUtc <= i.BookedAtUtc
                   )
             ))
    )
        THROW 51102, 'Pass earlier required tests before booking this stage.', 2;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        LEFT JOIN deleted d ON d.AppointmentId = i.AppointmentId
        JOIN dvld.TestAppointments prior ON prior.AppointmentId = i.PreviousAppointmentId
        LEFT JOIN dvld.Tests result ON result.AppointmentId = prior.AppointmentId
        WHERE d.AppointmentId IS NULL AND
            (i.AttemptNumber <> prior.AttemptNumber + 1 OR i.BookedAtUtc < prior.BookedAtUtc
             OR (prior.AppointmentStatus <> 'CANCELLED' AND
                 (result.AppointmentId IS NULL OR result.Passed = 1 OR result.RecordedAtUtc > i.BookedAtUtc)))
    )
        THROW 51102, 'Rebooking must follow the immediately preceding failed or cancelled appointment.', 3;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_Tests_RecordResult
ON dvld.Tests AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
        THROW 51107, 'Recorded test results cannot be rewritten or deleted.', 5;

    DECLARE @lock int;
    SELECT @lock = a.ApplicationId
    FROM dvld.Applications a WITH (UPDLOCK, HOLDLOCK)
    JOIN dvld.TestAppointments t ON t.ApplicationId = a.ApplicationId
    JOIN inserted i ON i.AppointmentId = t.AppointmentId;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        JOIN dvld.TestAppointments t ON t.AppointmentId = i.AppointmentId
        JOIN dvld.Applications a ON a.ApplicationId = t.ApplicationId
        WHERE t.AppointmentStatus <> 'OPEN' OR a.StatusCode <> 'PENDING' OR i.TakenAtUtc < t.ScheduledAtUtc
    )
        THROW 51103, 'Only an open appointment at or after its scheduled time can receive a result.', 1;

    UPDATE t SET AppointmentStatus = 'RECORDED'
    FROM dvld.TestAppointments t JOIN inserted i ON i.AppointmentId = t.AppointmentId;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_Drivers_KeepIdentity
ON dvld.Drivers AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
        THROW 51107, 'Driver identity and registration history cannot be rewritten or deleted.', 6;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_Licenses_Validate
ON dvld.Licenses AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS (SELECT 1 FROM inserted i WHERE i.LicenseId = d.LicenseId))
        THROW 51107, 'License history cannot be deleted.', 7;

    DECLARE @lock int;
    SELECT @lock = l.LicenseId
    FROM dvld.Licenses l WITH (UPDLOCK, HOLDLOCK)
    JOIN inserted i ON i.PreviousLicenseId = l.LicenseId;

    IF EXISTS
    (
        SELECT 1 FROM inserted i JOIN deleted d ON d.LicenseId = i.LicenseId
        WHERE d.SupersededAtUtc IS NOT NULL OR i.SupersededAtUtc IS NULL
            OR EXISTS (SELECT 1 FROM dvld.DetainedLicenses x WHERE x.LicenseId = i.LicenseId AND x.ReleasedAtUtc IS NULL)
            OR EXISTS
            (
                SELECT i.ApplicationId, i.DriverId, i.LicenseClassId, i.PreviousLicenseId, i.IssuedOn, i.ExpiresOn, i.IssueFee, i.CurrencyCode
                EXCEPT
                SELECT d.ApplicationId, d.DriverId, d.LicenseClassId, d.PreviousLicenseId, d.IssuedOn, d.ExpiresOn, d.IssueFee, d.CurrencyCode
            )
    )
        THROW 51104, 'Only a current, non-detained license can be marked superseded.', 1;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        LEFT JOIN deleted d ON d.LicenseId = i.LicenseId
        JOIN dvld.Applications a WITH (UPDLOCK, HOLDLOCK) ON a.ApplicationId = i.ApplicationId
        JOIN dvld.Drivers driver ON driver.DriverId = i.DriverId
        JOIN dvld.People p ON p.PersonId = driver.PersonId
        JOIN dvld.LicenseClasses c ON c.LicenseClassId = i.LicenseClassId
        LEFT JOIN dvld.Licenses previous ON previous.LicenseId = i.PreviousLicenseId
        LEFT JOIN dvld.Applications previousApplication ON previousApplication.ApplicationId = previous.ApplicationId
        WHERE d.LicenseId IS NULL AND
        (
            i.SupersededAtUtc IS NOT NULL OR a.StatusCode <> 'PENDING' OR a.PersonId <> driver.PersonId
            OR a.LicenseClassId <> i.LicenseClassId OR i.IssuedOn < CONVERT(date, a.CreatedAtUtc)
            OR a.ApplicationTypeCode NOT IN ('FIRST_LOCAL','RENEWAL','LOST_REPLACEMENT','DAMAGED_REPLACEMENT')
            OR (a.ApplicationTypeCode = 'FIRST_LOCAL' AND
                (i.PreviousLicenseId IS NOT NULL OR i.IssuedOn < DATEADD(year, c.MinimumAge, p.BirthDate)
                 OR i.ExpiresOn <> DATEADD(year, c.ValidityYears, i.IssuedOn)
                 OR NOT EXISTS (SELECT 1 FROM dvld.LocalDrivingLicenseApplications l WHERE l.ApplicationId = i.ApplicationId)))
            OR (a.ApplicationTypeCode <> 'FIRST_LOCAL' AND
                (previous.LicenseId IS NULL OR previous.SupersededAtUtc IS NULL
                 OR CONVERT(date, previous.SupersededAtUtc) <> i.IssuedOn OR previousApplication.StatusCode <> 'COMPLETED'))
            OR (a.ApplicationTypeCode = 'RENEWAL' AND i.ExpiresOn <>
                DATEADD(year, c.ValidityYears, CASE WHEN previous.ExpiresOn > i.IssuedOn THEN previous.ExpiresOn ELSE i.IssuedOn END))
            OR (a.ApplicationTypeCode IN ('LOST_REPLACEMENT','DAMAGED_REPLACEMENT') AND
                (previous.ExpiresOn < i.IssuedOn OR previous.ExpiresOn <> i.ExpiresOn))
            OR EXISTS
            (
                SELECT 1 FROM dvld.ApplicationTypeTests required
                WHERE required.ApplicationTypeCode = a.ApplicationTypeCode AND NOT EXISTS
                (
                    SELECT 1 FROM dvld.TestAppointments t JOIN dvld.Tests result ON result.AppointmentId = t.AppointmentId
                    WHERE t.ApplicationId = i.ApplicationId AND t.TestTypeCode = required.TestTypeCode AND result.Passed = 1
                      AND CONVERT(date, result.RecordedAtUtc) <= i.IssuedOn
                )
            )
        )
    )
        THROW 51104, 'Local issuance requires the matching application, predecessor, dates and passed tests.', 2;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_InternationalLicenses_Validate
ON dvld.InternationalLicenses AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
        THROW 51107, 'International license history cannot be rewritten or deleted.', 8;

    DECLARE @lock int;
    SELECT @lock = l.LicenseId
    FROM dvld.Licenses l WITH (UPDLOCK, HOLDLOCK) JOIN inserted i ON i.LocalLicenseId = l.LicenseId;

    SELECT @lock = d.DriverId
    FROM dvld.Drivers d WITH (UPDLOCK, HOLDLOCK)
    JOIN dvld.Licenses l ON l.DriverId = d.DriverId
    JOIN inserted i ON i.LocalLicenseId = l.LicenseId;

    IF EXISTS (SELECT 1 FROM inserted) AND NOT EXISTS (SELECT 1 FROM dvld.SystemSettings WHERE SettingsId = 1)
        THROW 51105, 'International validity must be configured before issuance.', 1;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        JOIN dvld.Licenses l ON l.LicenseId = i.LocalLicenseId
        JOIN dvld.Applications localApplication ON localApplication.ApplicationId = l.ApplicationId
        JOIN dvld.LicenseClasses c ON c.LicenseClassId = l.LicenseClassId
        JOIN dvld.Drivers d ON d.DriverId = l.DriverId
        JOIN dvld.Applications a WITH (UPDLOCK, HOLDLOCK) ON a.ApplicationId = i.ApplicationId
        JOIN dvld.SystemSettings settings ON settings.SettingsId = 1
        OUTER APPLY
        (
            SELECT TOP (1) prior.InternationalLicenseId, prior.ExpiresOn
            FROM dvld.InternationalLicenses prior
            JOIN dvld.Licenses basis ON basis.LicenseId = prior.LocalLicenseId
            WHERE basis.DriverId = d.DriverId AND prior.InternationalLicenseId <> i.InternationalLicenseId
            ORDER BY prior.IssuedOn DESC, prior.InternationalLicenseId DESC
        ) previous
        WHERE c.ClassCode <> 'ORDINARY_CAR' OR localApplication.StatusCode <> 'COMPLETED' OR l.SupersededAtUtc IS NOT NULL OR
            i.IssuedOn < l.IssuedOn OR i.IssuedOn < CONVERT(date, a.CreatedAtUtc) OR i.IssuedOn > l.ExpiresOn OR
            i.ExpiresOn <> CASE WHEN DATEADD(year, settings.InternationalValidityYears, i.IssuedOn) < l.ExpiresOn
                THEN DATEADD(year, settings.InternationalValidityYears, i.IssuedOn) ELSE l.ExpiresOn END OR
            a.PersonId <> d.PersonId OR a.LicenseClassId <> l.LicenseClassId OR
            a.ApplicationTypeCode <> 'INTERNATIONAL' OR a.StatusCode <> 'PENDING' OR
            EXISTS
            (
                SELECT 1 FROM dvld.DetainedLicenses x WHERE x.LicenseId = l.LicenseId AND
                    (x.ReleasedAtUtc IS NULL OR
                     (CONVERT(date, x.DetainedAtUtc) < i.IssuedOn AND CONVERT(date, x.ReleasedAtUtc) > i.IssuedOn))
            ) OR
            ISNULL(i.PreviousInternationalLicenseId, 0) <> ISNULL(previous.InternationalLicenseId, 0) OR
            previous.ExpiresOn >= i.IssuedOn
    )
        THROW 51105, 'International issuance requires a valid non-detained ordinary car license and a non-overlapping history.', 2;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_DetainedLicenses_Validate
ON dvld.DetainedLicenses AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS (SELECT 1 FROM inserted i WHERE i.DetentionId = d.DetentionId))
        THROW 51107, 'Detention history cannot be deleted.', 9;

    DECLARE @lock int;
    SELECT @lock = l.LicenseId
    FROM dvld.Licenses l WITH (UPDLOCK, HOLDLOCK)
    JOIN (SELECT DISTINCT LicenseId FROM inserted) i ON i.LicenseId = l.LicenseId;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        LEFT JOIN deleted d ON d.DetentionId = i.DetentionId
        JOIN dvld.Licenses l ON l.LicenseId = i.LicenseId
        JOIN dvld.Applications localApplication ON localApplication.ApplicationId = l.ApplicationId
        WHERE d.DetentionId IS NULL AND
        (
            i.ReleasedAtUtc IS NOT NULL OR l.SupersededAtUtc IS NOT NULL OR localApplication.StatusCode <> 'COMPLETED'
            OR CONVERT(date, i.DetainedAtUtc) NOT BETWEEN l.IssuedOn AND l.ExpiresOn
            OR EXISTS
            (
                SELECT 1 FROM dvld.DetainedLicenses prior
                WHERE prior.LicenseId = i.LicenseId AND prior.DetentionId <> i.DetentionId
                  AND prior.ReleasedAtUtc > i.DetainedAtUtc
            )
        )
    )
        THROW 51106, 'Detention requires a currently valid local license and cannot overlap past detentions.', 1;

    IF EXISTS
    (
        SELECT 1 FROM inserted i
        JOIN deleted d ON d.DetentionId = i.DetentionId
        JOIN dvld.Licenses l ON l.LicenseId = i.LicenseId
        JOIN dvld.Drivers driver ON driver.DriverId = l.DriverId
        LEFT JOIN dvld.Applications a WITH (UPDLOCK, HOLDLOCK) ON a.ApplicationId = i.ReleaseApplicationId
        WHERE d.ReleasedAtUtc IS NOT NULL OR i.ReleasedAtUtc IS NULL OR a.ApplicationId IS NULL
            OR l.SupersededAtUtc IS NOT NULL OR a.StatusCode <> 'PENDING' OR a.ApplicationTypeCode <> 'RELEASE'
            OR a.PersonId <> driver.PersonId OR a.LicenseClassId <> l.LicenseClassId OR a.CreatedAtUtc > i.ReleasedAtUtc
            OR EXISTS
            (
                SELECT i.LicenseId, i.DetainedAtUtc, i.DetainedByUserId, i.Reason, i.FineAmount, i.FineCurrencyCode
                EXCEPT
                SELECT d.LicenseId, d.DetainedAtUtc, d.DetainedByUserId, d.Reason, d.FineAmount, d.FineCurrencyCode
            )
    )
        THROW 51106, 'Release requires the matching pending application and preserves original detention details.', 2;
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_AuditLogs_AppendOnly
ON dvld.AuditLogs AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
        THROW 51107, 'Audit history is append-only.', 10;
END;
GO

COMMIT TRANSACTION;
PRINT N'002_INTEGRITY ready.';
GO
