-- Run through Database/Initialize.sql in SQLCMD mode.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'DVLD_Portfolio' OR
   APPLOCK_MODE('public', N'DVLD_Portfolio.deploy', 'Session') <> 'Exclusive'
    THROW 51001, 'Run this stage through Database/Initialize.sql.', 2;

IF OBJECT_ID(N'dvld.SchemaMigrations', N'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode = '001_SCHEMA')
        THROW 51002, 'The schema migration marker is missing. Setup stopped.', 1;
    PRINT N'001_SCHEMA already applied.';
    RETURN;
END;

BEGIN TRANSACTION;

EXEC(N'CREATE SCHEMA dvld AUTHORIZATION dbo;');
EXEC(N'CREATE SCHEMA reporting AUTHORIZATION dbo;');

CREATE TABLE dvld.SchemaMigrations
(
    MigrationCode varchar(40) NOT NULL CONSTRAINT PK_SchemaMigrations PRIMARY KEY,
    AppliedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_SchemaMigrations_Applied DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dvld.Countries
(
    CountryCode char(2) NOT NULL CONSTRAINT PK_Countries PRIMARY KEY,
    CountryName nvarchar(100) NOT NULL CONSTRAINT UQ_Countries_Name UNIQUE,
    CONSTRAINT CK_Countries_Code CHECK (CountryCode COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z]')
);

CREATE TABLE dvld.Currencies
(
    CurrencyCode char(3) NOT NULL CONSTRAINT PK_Currencies PRIMARY KEY,
    CurrencyName nvarchar(80) NOT NULL,
    DecimalPlaces tinyint NOT NULL,
    CONSTRAINT CK_Currencies_Code CHECK (CurrencyCode COLLATE Latin1_General_100_BIN2 LIKE '[A-Z][A-Z][A-Z]'),
    CONSTRAINT CK_Currencies_DecimalPlaces CHECK (DecimalPlaces <= 3)
);

CREATE TABLE dvld.People
(
    PersonId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_People PRIMARY KEY,
    NationalNumber nvarchar(32) COLLATE Latin1_General_100_CI_AS_SC NOT NULL CONSTRAINT UQ_People_NationalNumber UNIQUE,
    FullName nvarchar(160) NOT NULL,
    BirthDate date NOT NULL,
    CountryCode char(2) NULL CONSTRAINT FK_People_Country REFERENCES dvld.Countries(CountryCode),
    Phone nvarchar(40) NULL,
    Email nvarchar(254) NULL,
    MailingAddress nvarchar(500) NULL,
    ProfilePhoto varbinary(max) NULL,
    ArchivedAtUtc datetime2(3) NULL,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_People_Created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_People_Identity CHECK (LEN(TRIM(NationalNumber)) > 0 AND DATALENGTH(NationalNumber) = DATALENGTH(TRIM(NationalNumber)) AND LEN(TRIM(FullName)) > 0),
    CONSTRAINT CK_People_BirthDate CHECK (BirthDate >= '19000101' AND BirthDate <= CONVERT(date, CreatedAtUtc)),
    CONSTRAINT CK_People_Photo CHECK (ProfilePhoto IS NULL OR DATALENGTH(ProfilePhoto) BETWEEN 1 AND 5242880),
    CONSTRAINT CK_People_Archive CHECK (ArchivedAtUtc IS NULL OR ArchivedAtUtc >= CreatedAtUtc)
);

CREATE TABLE dvld.Users
(
    UserId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
    PersonId int NOT NULL CONSTRAINT UQ_Users_Person UNIQUE CONSTRAINT FK_Users_Person REFERENCES dvld.People(PersonId),
    Username nvarchar(80) COLLATE Latin1_General_100_CI_AS_SC NOT NULL CONSTRAINT UQ_Users_Username UNIQUE,
    IsActive bit NOT NULL CONSTRAINT DF_Users_Active DEFAULT 1,
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Users_Created DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_Users_Username CHECK (LEN(Username) BETWEEN 3 AND 80 AND Username NOT LIKE N'% %' AND Username NOT LIKE N'%' + NCHAR(9) + N'%')
);

CREATE TABLE dvld.UserCredentials
(
    UserId int NOT NULL CONSTRAINT PK_UserCredentials PRIMARY KEY CONSTRAINT FK_UserCredentials_User REFERENCES dvld.Users(UserId),
    PasswordHash varbinary(128) NOT NULL,
    PasswordSalt varbinary(64) NOT NULL,
    PasswordAlgorithm varchar(40) NOT NULL,
    AlgorithmParameters nvarchar(1000) NOT NULL,
    ChangedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_UserCredentials_Changed DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_UserCredentials_Hash CHECK (DATALENGTH(PasswordHash) >= 16 AND DATALENGTH(PasswordSalt) >= 16 AND LEN(TRIM(PasswordAlgorithm)) > 0),
    CONSTRAINT CK_UserCredentials_Parameters CHECK (ISJSON(AlgorithmParameters) = 1 AND LEFT(LTRIM(AlgorithmParameters), 1) = N'{')
);

CREATE TABLE dvld.Roles
(
    RoleId smallint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
    RoleCode varchar(32) NOT NULL CONSTRAINT UQ_Roles_Code UNIQUE,
    RoleName nvarchar(80) NOT NULL CONSTRAINT UQ_Roles_Name UNIQUE
);

CREATE TABLE dvld.Permissions
(
    PermissionId smallint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Permissions PRIMARY KEY,
    PermissionCode varchar(32) NOT NULL CONSTRAINT UQ_Permissions_Code UNIQUE,
    PermissionName nvarchar(100) NOT NULL
);

CREATE TABLE dvld.UserRoles
(
    UserId int NOT NULL CONSTRAINT FK_UserRoles_User REFERENCES dvld.Users(UserId),
    RoleId smallint NOT NULL CONSTRAINT FK_UserRoles_Role REFERENCES dvld.Roles(RoleId),
    CONSTRAINT PK_UserRoles PRIMARY KEY (UserId, RoleId)
);

CREATE TABLE dvld.RolePermissions
(
    RoleId smallint NOT NULL CONSTRAINT FK_RolePermissions_Role REFERENCES dvld.Roles(RoleId),
    PermissionId smallint NOT NULL CONSTRAINT FK_RolePermissions_Permission REFERENCES dvld.Permissions(PermissionId),
    CONSTRAINT PK_RolePermissions PRIMARY KEY (RoleId, PermissionId)
);

CREATE TABLE dvld.ApplicationTypes
(
    ApplicationTypeCode varchar(24) NOT NULL CONSTRAINT PK_ApplicationTypes PRIMARY KEY,
    ApplicationTypeName nvarchar(100) NOT NULL CONSTRAINT UQ_ApplicationTypes_Name UNIQUE,
    DefaultFee decimal(12,3) NOT NULL,
    CurrencyCode char(3) NOT NULL CONSTRAINT FK_ApplicationTypes_Currency REFERENCES dvld.Currencies(CurrencyCode),
    IsActive bit NOT NULL CONSTRAINT DF_ApplicationTypes_Active DEFAULT 1,
    CONSTRAINT CK_ApplicationTypes_Fee CHECK (DefaultFee >= 0)
);

CREATE TABLE dvld.LicenseClasses
(
    LicenseClassId smallint IDENTITY(1,1) NOT NULL CONSTRAINT PK_LicenseClasses PRIMARY KEY,
    ClassCode varchar(24) NOT NULL CONSTRAINT UQ_LicenseClasses_Code UNIQUE,
    ClassName nvarchar(100) NOT NULL CONSTRAINT UQ_LicenseClasses_Name UNIQUE,
    MinimumAge tinyint NOT NULL,
    ValidityYears tinyint NOT NULL,
    DefaultIssueFee decimal(12,3) NOT NULL,
    CurrencyCode char(3) NOT NULL CONSTRAINT FK_LicenseClasses_Currency REFERENCES dvld.Currencies(CurrencyCode),
    IsActive bit NOT NULL CONSTRAINT DF_LicenseClasses_Active DEFAULT 1,
    CONSTRAINT CK_LicenseClasses_Age CHECK (MinimumAge BETWEEN 16 AND 100),
    CONSTRAINT CK_LicenseClasses_Validity CHECK (ValidityYears BETWEEN 1 AND 25),
    CONSTRAINT CK_LicenseClasses_Fee CHECK (DefaultIssueFee >= 0)
);

CREATE TABLE dvld.TestTypes
(
    TestTypeCode varchar(16) NOT NULL CONSTRAINT PK_TestTypes PRIMARY KEY,
    TestTypeName nvarchar(80) NOT NULL CONSTRAINT UQ_TestTypes_Name UNIQUE,
    DefaultFee decimal(12,3) NOT NULL,
    CurrencyCode char(3) NOT NULL CONSTRAINT FK_TestTypes_Currency REFERENCES dvld.Currencies(CurrencyCode),
    CONSTRAINT CK_TestTypes_Fee CHECK (DefaultFee >= 0)
);

CREATE TABLE dvld.ApplicationTypeTests
(
    ApplicationTypeCode varchar(24) NOT NULL CONSTRAINT FK_ApplicationTypeTests_ApplicationType REFERENCES dvld.ApplicationTypes(ApplicationTypeCode),
    TestTypeCode varchar(16) NOT NULL CONSTRAINT FK_ApplicationTypeTests_TestType REFERENCES dvld.TestTypes(TestTypeCode),
    SequenceNumber tinyint NOT NULL,
    CONSTRAINT PK_ApplicationTypeTests PRIMARY KEY (ApplicationTypeCode, TestTypeCode),
    CONSTRAINT UQ_ApplicationTypeTests_Sequence UNIQUE (ApplicationTypeCode, SequenceNumber),
    CONSTRAINT CK_ApplicationTypeTests_Sequence CHECK (SequenceNumber > 0)
);

CREATE TABLE dvld.Applications
(
    ApplicationId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Applications PRIMARY KEY,
    PersonId int NOT NULL CONSTRAINT FK_Applications_Person REFERENCES dvld.People(PersonId),
    ApplicationTypeCode varchar(24) NOT NULL CONSTRAINT FK_Applications_Type REFERENCES dvld.ApplicationTypes(ApplicationTypeCode),
    LicenseClassId smallint NOT NULL CONSTRAINT FK_Applications_Class REFERENCES dvld.LicenseClasses(LicenseClassId),
    StatusCode varchar(12) NOT NULL CONSTRAINT DF_Applications_Status DEFAULT 'PENDING',
    ApplicationFee decimal(12,3) NOT NULL,
    CurrencyCode char(3) NOT NULL CONSTRAINT FK_Applications_Currency REFERENCES dvld.Currencies(CurrencyCode),
    Notes nvarchar(1200) NULL,
    CreatedByUserId int NOT NULL CONSTRAINT FK_Applications_Creator REFERENCES dvld.Users(UserId),
    CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Applications_Created DEFAULT SYSUTCDATETIME(),
    StatusChangedByUserId int NOT NULL CONSTRAINT FK_Applications_StatusActor REFERENCES dvld.Users(UserId),
    StatusChangedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Applications_StatusChanged DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_Applications_Status CHECK (StatusCode IN ('PENDING','COMPLETED','CANCELLED')),
    CONSTRAINT CK_Applications_StatusDate CHECK (StatusChangedAtUtc >= CreatedAtUtc),
    CONSTRAINT CK_Applications_Fee CHECK (ApplicationFee >= 0)
);

CREATE TABLE dvld.ApplicationStatusHistory
(
    StatusHistoryId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ApplicationStatusHistory PRIMARY KEY,
    ApplicationId int NOT NULL CONSTRAINT FK_StatusHistory_Application REFERENCES dvld.Applications(ApplicationId),
    StatusCode varchar(12) NOT NULL,
    ChangedAtUtc datetime2(3) NOT NULL,
    ChangedByUserId int NOT NULL CONSTRAINT FK_StatusHistory_Actor REFERENCES dvld.Users(UserId),
    CONSTRAINT UQ_StatusHistory_ApplicationStatus UNIQUE (ApplicationId, StatusCode),
    CONSTRAINT CK_StatusHistory_Status CHECK (StatusCode IN ('PENDING','COMPLETED','CANCELLED'))
);

CREATE TABLE dvld.LocalDrivingLicenseApplications
(
    ApplicationId int NOT NULL CONSTRAINT PK_LocalDrivingLicenseApplications PRIMARY KEY
        CONSTRAINT FK_LocalDrivingLicenseApplications_Application REFERENCES dvld.Applications(ApplicationId)
);

CREATE TABLE dvld.TestAppointments
(
    AppointmentId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_TestAppointments PRIMARY KEY,
    ApplicationId int NOT NULL CONSTRAINT FK_TestAppointments_Application REFERENCES dvld.Applications(ApplicationId),
    TestTypeCode varchar(16) NOT NULL CONSTRAINT FK_TestAppointments_Type REFERENCES dvld.TestTypes(TestTypeCode),
    AttemptNumber smallint NOT NULL,
    PreviousAppointmentId int NULL,
    BookedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_TestAppointments_Booked DEFAULT SYSUTCDATETIME(),
    ScheduledAtUtc datetime2(3) NOT NULL,
    AppointmentStatus varchar(10) NOT NULL CONSTRAINT DF_TestAppointments_Status DEFAULT 'OPEN',
    TestFee decimal(12,3) NOT NULL,
    CurrencyCode char(3) NOT NULL CONSTRAINT FK_TestAppointments_Currency REFERENCES dvld.Currencies(CurrencyCode),
    BookedByUserId int NOT NULL CONSTRAINT FK_TestAppointments_Booker REFERENCES dvld.Users(UserId),
    Notes nvarchar(1200) NULL,
    CONSTRAINT UQ_TestAppointments_Attempt UNIQUE (ApplicationId, TestTypeCode, AttemptNumber),
    CONSTRAINT UQ_TestAppointments_ParentLink UNIQUE (AppointmentId, ApplicationId, TestTypeCode),
    CONSTRAINT FK_TestAppointments_Previous FOREIGN KEY (PreviousAppointmentId, ApplicationId, TestTypeCode)
        REFERENCES dvld.TestAppointments(AppointmentId, ApplicationId, TestTypeCode),
    CONSTRAINT CK_TestAppointments_Attempt CHECK
        ((AttemptNumber = 1 AND PreviousAppointmentId IS NULL) OR
         (AttemptNumber > 1 AND PreviousAppointmentId IS NOT NULL AND PreviousAppointmentId <> AppointmentId)),
    CONSTRAINT CK_TestAppointments_Status CHECK (AppointmentStatus IN ('OPEN','RECORDED','CANCELLED')),
    CONSTRAINT CK_TestAppointments_Scheduled CHECK (ScheduledAtUtc > BookedAtUtc),
    CONSTRAINT CK_TestAppointments_Fee CHECK (TestFee >= 0)
);

CREATE TABLE dvld.Tests
(
    AppointmentId int NOT NULL CONSTRAINT PK_Tests PRIMARY KEY CONSTRAINT FK_Tests_Appointment REFERENCES dvld.TestAppointments(AppointmentId),
    Passed bit NOT NULL,
    TakenAtUtc datetime2(3) NOT NULL,
    RecordedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Tests_Recorded DEFAULT SYSUTCDATETIME(),
    RecordedByUserId int NOT NULL CONSTRAINT FK_Tests_Recorder REFERENCES dvld.Users(UserId),
    ResultNotes nvarchar(1200) NULL,
    CONSTRAINT CK_Tests_Date CHECK (RecordedAtUtc >= TakenAtUtc)
);

CREATE TABLE dvld.Drivers
(
    DriverId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Drivers PRIMARY KEY,
    PersonId int NOT NULL CONSTRAINT UQ_Drivers_Person UNIQUE CONSTRAINT FK_Drivers_Person REFERENCES dvld.People(PersonId),
    RegisteredAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Drivers_Registered DEFAULT SYSUTCDATETIME()
);

CREATE TABLE dvld.Licenses
(
    LicenseId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Licenses PRIMARY KEY,
    ApplicationId int NOT NULL CONSTRAINT UQ_Licenses_Application UNIQUE CONSTRAINT FK_Licenses_Application REFERENCES dvld.Applications(ApplicationId),
    DriverId int NOT NULL CONSTRAINT FK_Licenses_Driver REFERENCES dvld.Drivers(DriverId),
    LicenseClassId smallint NOT NULL CONSTRAINT FK_Licenses_Class REFERENCES dvld.LicenseClasses(LicenseClassId),
    PreviousLicenseId int NULL,
    IssuedOn date NOT NULL,
    ExpiresOn date NOT NULL,
    SupersededAtUtc datetime2(3) NULL,
    IssueFee decimal(12,3) NOT NULL,
    CurrencyCode char(3) NOT NULL CONSTRAINT FK_Licenses_Currency REFERENCES dvld.Currencies(CurrencyCode),
    CONSTRAINT UQ_Licenses_ParentLink UNIQUE (LicenseId, DriverId, LicenseClassId),
    CONSTRAINT FK_Licenses_Previous FOREIGN KEY (PreviousLicenseId, DriverId, LicenseClassId)
        REFERENCES dvld.Licenses(LicenseId, DriverId, LicenseClassId),
    CONSTRAINT CK_Licenses_Dates CHECK (ExpiresOn >= IssuedOn AND (SupersededAtUtc IS NULL OR SupersededAtUtc >= IssuedOn)),
    CONSTRAINT CK_Licenses_Previous CHECK (PreviousLicenseId IS NULL OR PreviousLicenseId <> LicenseId),
    CONSTRAINT CK_Licenses_Fee CHECK (IssueFee >= 0)
);

CREATE TABLE dvld.InternationalLicenses
(
    InternationalLicenseId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_InternationalLicenses PRIMARY KEY,
    ApplicationId int NOT NULL CONSTRAINT UQ_InternationalLicenses_Application UNIQUE
        CONSTRAINT FK_InternationalLicenses_Application REFERENCES dvld.Applications(ApplicationId),
    LocalLicenseId int NOT NULL CONSTRAINT FK_InternationalLicenses_Local REFERENCES dvld.Licenses(LicenseId),
    PreviousInternationalLicenseId int NULL CONSTRAINT FK_InternationalLicenses_Previous
        REFERENCES dvld.InternationalLicenses(InternationalLicenseId),
    IssuedOn date NOT NULL,
    ExpiresOn date NOT NULL,
    CONSTRAINT CK_InternationalLicenses_Dates CHECK (ExpiresOn >= IssuedOn),
    CONSTRAINT CK_InternationalLicenses_Previous CHECK
        (PreviousInternationalLicenseId IS NULL OR PreviousInternationalLicenseId <> InternationalLicenseId)
);

CREATE TABLE dvld.DetainedLicenses
(
    DetentionId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_DetainedLicenses PRIMARY KEY,
    LicenseId int NOT NULL CONSTRAINT FK_DetainedLicenses_License REFERENCES dvld.Licenses(LicenseId),
    DetainedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_DetainedLicenses_Detained DEFAULT SYSUTCDATETIME(),
    DetainedByUserId int NOT NULL CONSTRAINT FK_DetainedLicenses_Detainer REFERENCES dvld.Users(UserId),
    Reason nvarchar(500) NOT NULL,
    FineAmount decimal(12,3) NOT NULL,
    FineCurrencyCode char(3) NOT NULL CONSTRAINT FK_DetainedLicenses_Currency REFERENCES dvld.Currencies(CurrencyCode),
    ReleasedAtUtc datetime2(3) NULL,
    ReleasedByUserId int NULL CONSTRAINT FK_DetainedLicenses_Releaser REFERENCES dvld.Users(UserId),
    ReleaseApplicationId int NULL CONSTRAINT FK_DetainedLicenses_ReleaseApplication REFERENCES dvld.Applications(ApplicationId),
    CONSTRAINT CK_DetainedLicenses_Reason CHECK (LEN(TRIM(Reason)) > 0),
    CONSTRAINT CK_DetainedLicenses_Fine CHECK (FineAmount >= 0),
    CONSTRAINT CK_DetainedLicenses_Release CHECK
        ((ReleasedAtUtc IS NULL AND ReleasedByUserId IS NULL AND ReleaseApplicationId IS NULL) OR
         (ReleasedAtUtc IS NOT NULL AND ReleasedByUserId IS NOT NULL AND ReleaseApplicationId IS NOT NULL AND ReleasedAtUtc >= DetainedAtUtc))
);

CREATE TABLE dvld.AuditLogs
(
    AuditLogId bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditLogs PRIMARY KEY,
    OccurredAtUtc datetime2(3) NOT NULL CONSTRAINT DF_AuditLogs_Occurred DEFAULT SYSUTCDATETIME(),
    ActorUserId int NULL CONSTRAINT FK_AuditLogs_Actor REFERENCES dvld.Users(UserId),
    ActorName nvarchar(80) NOT NULL,
    ActionCode varchar(48) NOT NULL,
    EntityType varchar(48) NOT NULL,
    EntityKey nvarchar(80) NOT NULL,
    Details nvarchar(1200) NULL,
    CONSTRAINT CK_AuditLogs_Required CHECK
        (LEN(TRIM(ActorName)) > 0 AND LEN(TRIM(ActionCode)) > 0 AND LEN(TRIM(EntityType)) > 0 AND LEN(TRIM(EntityKey)) > 0)
);

CREATE TABLE dvld.SystemSettings
(
    SettingsId tinyint NOT NULL CONSTRAINT PK_SystemSettings PRIMARY KEY,
    OfficeName nvarchar(100) NOT NULL,
    DefaultCurrencyCode char(3) NOT NULL CONSTRAINT FK_SystemSettings_Currency REFERENCES dvld.Currencies(CurrencyCode),
    InternationalValidityYears tinyint NOT NULL,
    RecentActivityLimit tinyint NOT NULL,
    ShowSuccessDialogs bit NOT NULL,
    CONSTRAINT CK_SystemSettings_Id CHECK (SettingsId = 1),
    CONSTRAINT CK_SystemSettings_Office CHECK (LEN(TRIM(OfficeName)) > 0),
    CONSTRAINT CK_SystemSettings_International CHECK (InternationalValidityYears BETWEEN 1 AND 5),
    CONSTRAINT CK_SystemSettings_Activity CHECK (RecentActivityLimit BETWEEN 3 AND 25)
);

INSERT dvld.SchemaMigrations(MigrationCode) VALUES ('001_SCHEMA');
COMMIT TRANSACTION;
PRINT N'001_SCHEMA applied.';
GO
