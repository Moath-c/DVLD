:ON ERROR EXIT
USE [DVLD_Portfolio];
GO
SET XACT_ABORT ON;
SET NOCOUNT ON;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE class=0 AND name=N'DVLD.Portfolio.Owner'
    AND CONVERT(nvarchar(100),value)=N'DVLD Portfolio v1')
    THROW 51001,'The target is not a DVLD Portfolio database.',8;

BEGIN TRANSACTION;
DECLARE @lock int;
EXEC @lock=sys.sp_getapplock @Resource=N'DVLD_Portfolio.deploy',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
IF @lock<0 THROW 51000,'Could not acquire the backend deployment lock.',8;
IF NOT EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode='004_VIEWS_ACCESS')
    THROW 51002,'Run Phase 2 initialization first.',8;

IF COL_LENGTH('dvld.Tests','Score') IS NULL
    ALTER TABLE dvld.Tests ADD Score tinyint NULL CONSTRAINT CK_Tests_Score CHECK(Score BETWEEN 0 AND 100);
IF COL_LENGTH('dvld.InternationalLicenses','ReplacedAtUtc') IS NULL
BEGIN
    ALTER TABLE dvld.InternationalLicenses ADD ReplacedAtUtc datetime2(3) NULL;
    EXEC(N'ALTER TABLE dvld.InternationalLicenses ADD CONSTRAINT CK_InternationalLicenses_Replacement
        CHECK(ReplacedAtUtc IS NULL OR CONVERT(date,ReplacedAtUtc) BETWEEN IssuedOn AND ExpiresOn);');
END;
IF OBJECT_ID('dvld.RenewalRequests','U') IS NULL
BEGIN
    CREATE TABLE dvld.RenewalRequests
    (
        ApplicationId int NOT NULL CONSTRAINT PK_RenewalRequests PRIMARY KEY
            CONSTRAINT FK_RenewalRequests_Application REFERENCES dvld.Applications(ApplicationId),
        LicenseId int NOT NULL CONSTRAINT FK_RenewalRequests_License REFERENCES dvld.Licenses(LicenseId)
    );
END;
GO
CREATE OR ALTER TRIGGER dvld.TR_RenewalRequests_Validate
ON dvld.RenewalRequests AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted) THROW 51107,'Renewal source history is immutable.',11;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dvld.Applications a ON a.ApplicationId=i.ApplicationId
        JOIN dvld.Licenses l ON l.LicenseId=i.LicenseId JOIN dvld.Drivers d ON d.DriverId=l.DriverId
        WHERE a.ApplicationTypeCode<>'RENEWAL' OR a.StatusCode<>'PENDING'
            OR a.PersonId<>d.PersonId OR a.LicenseClassId<>l.LicenseClassId OR l.SupersededAtUtc IS NOT NULL)
        THROW 51111,'The renewal must reference the current license for this applicant and class.',1;
END;
GO
CREATE OR ALTER PROC dvld.ReadCredential @Username nvarchar(80)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT u.UserId,u.Username,u.IsActive,
        CONVERT(bit,CASE WHEN p.ArchivedAtUtc IS NULL THEN 1 ELSE 0 END) AS PersonAvailable,
        c.PasswordHash,c.PasswordSalt,c.PasswordAlgorithm,c.AlgorithmParameters
    FROM dvld.Users u JOIN dvld.People p ON p.PersonId=u.PersonId
    LEFT JOIN dvld.UserCredentials c ON c.UserId=u.UserId WHERE u.Username=@Username;
END;
GO
CREATE OR ALTER PROC dvld.WriteCredential
    @UserId int,@Hash varbinary(128),@Salt varbinary(64),@Algorithm varchar(40),@Parameters nvarchar(1000)
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 THROW 51109,'Credential updates require a transaction.',2;
    UPDATE dvld.UserCredentials WITH(UPDLOCK,SERIALIZABLE) SET PasswordHash=@Hash,PasswordSalt=@Salt,
        PasswordAlgorithm=@Algorithm,AlgorithmParameters=@Parameters,ChangedAtUtc=SYSUTCDATETIME()
    WHERE UserId=@UserId;
    IF @@ROWCOUNT=0
        INSERT dvld.UserCredentials(UserId,PasswordHash,PasswordSalt,PasswordAlgorithm,AlgorithmParameters)
        VALUES(@UserId,@Hash,@Salt,@Algorithm,@Parameters);
END;
GO
CREATE OR ALTER PROC dvld.ActiveAdministratorCount
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(*) AS Total FROM dvld.Users u JOIN dvld.UserCredentials c ON c.UserId=u.UserId
    JOIN dvld.People p ON p.PersonId=u.PersonId
    WHERE u.IsActive=1 AND p.ArchivedAtUtc IS NULL AND EXISTS
    (
        SELECT 1 FROM dvld.UserRoles ur JOIN dvld.Roles r ON r.RoleId=ur.RoleId
        WHERE r.RoleCode='ADMINISTRATOR' AND ur.UserId=u.UserId
    );
END;
GO

CREATE OR ALTER TRIGGER dvld.TR_InternationalLicenses_Validate
ON dvld.InternationalLicenses AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS
        (SELECT 1 FROM inserted i WHERE i.InternationalLicenseId=d.InternationalLicenseId))
        THROW 51107,'International license history cannot be deleted.',8;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.InternationalLicenseId=i.InternationalLicenseId
        WHERE d.ReplacedAtUtc IS NOT NULL OR i.ReplacedAtUtc IS NULL
           OR EXISTS(SELECT i.ApplicationId,i.LocalLicenseId,i.PreviousInternationalLicenseId,i.IssuedOn,i.ExpiresOn
                EXCEPT SELECT d.ApplicationId,d.LocalLicenseId,d.PreviousInternationalLicenseId,d.IssuedOn,d.ExpiresOn))
        THROW 51105,'Only the replacement timestamp can be set on an existing international license.',3;

    DECLARE @lock int;
    SELECT @lock=l.LicenseId FROM dvld.Licenses l WITH(UPDLOCK,HOLDLOCK) JOIN inserted i ON i.LocalLicenseId=l.LicenseId;
    SELECT @lock=d.DriverId FROM dvld.Drivers d WITH(UPDLOCK,HOLDLOCK)
        JOIN dvld.Licenses l ON l.DriverId=d.DriverId JOIN inserted i ON i.LocalLicenseId=l.LicenseId;

    IF EXISTS(SELECT 1 FROM inserted) AND NOT EXISTS(SELECT 1 FROM dvld.SystemSettings WHERE SettingsId=1)
        THROW 51105,'International validity must be configured before issuance.',1;
    IF EXISTS
    (
        SELECT 1 FROM inserted i LEFT JOIN deleted old ON old.InternationalLicenseId=i.InternationalLicenseId
        JOIN dvld.Licenses l ON l.LicenseId=i.LocalLicenseId
        JOIN dvld.Applications localApp ON localApp.ApplicationId=l.ApplicationId
        JOIN dvld.LicenseClasses c ON c.LicenseClassId=l.LicenseClassId
        JOIN dvld.Drivers d ON d.DriverId=l.DriverId
        JOIN dvld.Applications a WITH(UPDLOCK,HOLDLOCK) ON a.ApplicationId=i.ApplicationId
        JOIN dvld.SystemSettings settings ON settings.SettingsId=1
        OUTER APPLY (
            SELECT TOP(1) prior.InternationalLicenseId,prior.ExpiresOn,prior.ReplacedAtUtc
            FROM dvld.InternationalLicenses prior JOIN dvld.Licenses basis ON basis.LicenseId=prior.LocalLicenseId
            WHERE basis.DriverId=d.DriverId AND prior.InternationalLicenseId<>i.InternationalLicenseId
            ORDER BY prior.IssuedOn DESC,prior.InternationalLicenseId DESC
        ) previous
        WHERE old.InternationalLicenseId IS NULL AND (
            i.ReplacedAtUtc IS NOT NULL OR c.ClassCode<>'ORDINARY_CAR' OR localApp.StatusCode<>'COMPLETED'
            OR l.SupersededAtUtc IS NOT NULL OR i.IssuedOn<l.IssuedOn OR i.IssuedOn>l.ExpiresOn
            OR i.IssuedOn<CONVERT(date,a.CreatedAtUtc)
            OR i.ExpiresOn <> CASE WHEN DATEADD(year,settings.InternationalValidityYears,i.IssuedOn)<l.ExpiresOn
                THEN DATEADD(year,settings.InternationalValidityYears,i.IssuedOn) ELSE l.ExpiresOn END
            OR a.PersonId<>d.PersonId OR a.LicenseClassId<>l.LicenseClassId OR a.ApplicationTypeCode<>'INTERNATIONAL' OR a.StatusCode<>'PENDING'
            OR EXISTS(SELECT 1 FROM dvld.DetainedLicenses x WHERE x.LicenseId=l.LicenseId AND
                (x.ReleasedAtUtc IS NULL OR (CONVERT(date,x.DetainedAtUtc)<i.IssuedOn AND CONVERT(date,x.ReleasedAtUtc)>i.IssuedOn)))
            OR ISNULL(i.PreviousInternationalLicenseId,0)<>ISNULL(previous.InternationalLicenseId,0)
            OR (previous.ExpiresOn>=i.IssuedOn AND
                (previous.ReplacedAtUtc IS NULL OR CONVERT(date,previous.ReplacedAtUtc)<>i.IssuedOn))
        )
    )
        THROW 51105,'International issuance requires an eligible ordinary car license and valid predecessor history.',2;
END;
GO
CREATE OR ALTER VIEW reporting.vw_InternationalLicenseHistory AS
SELECT i.InternationalLicenseId,i.ApplicationId,i.LocalLicenseId,i.PreviousInternationalLicenseId,
       l.DriverId,d.PersonId,p.NationalNumber,p.FullName,i.IssuedOn,i.ExpiresOn,a.ApplicationFee,a.CurrencyCode,
       CASE WHEN i.ReplacedAtUtc IS NOT NULL THEN 'Superseded'
            WHEN i.ExpiresOn<CONVERT(date,SYSUTCDATETIME()) THEN 'Expired'
            WHEN i.IssuedOn>CONVERT(date,SYSUTCDATETIME()) THEN 'Not effective'
            ELSE 'Active' END AS LicenseStatus
FROM dvld.InternationalLicenses i JOIN dvld.Licenses l ON l.LicenseId=i.LocalLicenseId
JOIN dvld.Applications a ON a.ApplicationId=i.ApplicationId JOIN dvld.Drivers d ON d.DriverId=l.DriverId
JOIN dvld.People p ON p.PersonId=d.PersonId;
GO

IF DATABASE_PRINCIPAL_ID(N'dvld_runtime') IS NULL CREATE ROLE dvld_runtime AUTHORIZATION dbo;
IF DATABASE_PRINCIPAL_ID(N'dvld_provisioner') IS NULL CREATE ROLE dvld_provisioner AUTHORIZATION dbo;

GRANT SELECT ON SCHEMA::reporting TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.People TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Users TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Countries TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Currencies TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Roles TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Permissions TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.UserRoles TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.RolePermissions TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.ApplicationTypes TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Applications TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.ApplicationStatusHistory TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.ApplicationTypeTests TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.RenewalRequests TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.TestTypes TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.TestAppointments TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Tests TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Drivers TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.LicenseClasses TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.Licenses TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.DetainedLicenses TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.InternationalLicenses TO dvld_runtime;
GRANT SELECT ON OBJECT::dvld.SystemSettings TO dvld_runtime;
GRANT EXECUTE ON OBJECT::dvld.ReadCredential TO dvld_runtime;
GRANT EXECUTE ON OBJECT::dvld.WriteCredential TO dvld_runtime;
GRANT EXECUTE ON OBJECT::dvld.ActiveAdministratorCount TO dvld_runtime;

GRANT INSERT, DELETE ON OBJECT::dvld.People TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.People(NationalNumber,FullName,BirthDate,CountryCode,Phone,Email,MailingAddress,ProfilePhoto) TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.Users TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.Users(Username,IsActive) TO dvld_runtime;
GRANT INSERT, DELETE ON OBJECT::dvld.UserRoles TO dvld_runtime;
GRANT INSERT, DELETE ON OBJECT::dvld.RolePermissions TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.Applications TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.Applications(StatusCode,StatusChangedAtUtc,StatusChangedByUserId) TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.LocalDrivingLicenseApplications TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.RenewalRequests TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.TestAppointments TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.TestAppointments(AppointmentStatus) TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.Tests TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.Drivers TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.Licenses TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.Licenses(SupersededAtUtc) TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.InternationalLicenses TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.InternationalLicenses(ReplacedAtUtc) TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.DetainedLicenses TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.DetainedLicenses(ReleasedAtUtc,ReleasedByUserId,ReleaseApplicationId) TO dvld_runtime;
GRANT INSERT ON OBJECT::dvld.AuditLogs TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.ApplicationTypes(DefaultFee,CurrencyCode,IsActive) TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.TestTypes(DefaultFee,CurrencyCode) TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.LicenseClasses(ClassName,MinimumAge,ValidityYears,DefaultIssueFee,CurrencyCode,IsActive) TO dvld_runtime;
GRANT UPDATE ON OBJECT::dvld.SystemSettings(OfficeName,RecentActivityLimit,ShowSuccessDialogs,InternationalValidityYears,DefaultCurrencyCode) TO dvld_runtime;

IF NOT EXISTS(SELECT 1 FROM sys.database_role_members
    WHERE role_principal_id=DATABASE_PRINCIPAL_ID(N'dvld_runtime') AND member_principal_id=DATABASE_PRINCIPAL_ID(N'dvld_provisioner'))
    ALTER ROLE dvld_runtime ADD MEMBER dvld_provisioner;

IF NOT EXISTS(SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode='008_BACKEND')
    INSERT dvld.SchemaMigrations(MigrationCode) VALUES('008_BACKEND');
COMMIT TRANSACTION;
PRINT N'008_BACKEND ready.';
GO
