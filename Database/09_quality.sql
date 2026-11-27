:ON ERROR EXIT
USE [DVLD_Portfolio];
GO
SET XACT_ABORT ON;
SET NOCOUNT ON;
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE class=0 AND name=N'DVLD.Portfolio.Owner'
    AND CONVERT(nvarchar(100),value)=N'DVLD Portfolio v1')
    THROW 51001,'The target is not a DVLD Portfolio database.',9;

BEGIN TRANSACTION;
DECLARE @lock int;
EXEC @lock=sys.sp_getapplock @Resource=N'DVLD_Portfolio.deploy',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=15000;
IF @lock<0 THROW 51000,'Could not acquire the quality deployment lock.',9;
IF NOT EXISTS(SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode='008_BACKEND')
    THROW 51002,'Run backend initialization before the quality migration.',9;

IF COL_LENGTH('dvld.UserCredentials','SessionVersion') IS NULL
    ALTER TABLE dvld.UserCredentials ADD SessionVersion uniqueidentifier NOT NULL
        CONSTRAINT DF_UserCredentials_SessionVersion DEFAULT NEWID();

IF OBJECT_ID('dvld.SignInWindows','U') IS NULL
BEGIN
    CREATE TABLE dvld.SignInWindows
    (
        ScopeType tinyint NOT NULL,
        ScopeKey binary(32) NOT NULL,
        WindowStartedAtUtc datetime2(3) NOT NULL,
        Attempts tinyint NOT NULL,
        CONSTRAINT PK_SignInWindows PRIMARY KEY (ScopeType,ScopeKey),
        CONSTRAINT CK_SignInWindows_Scope CHECK (ScopeType IN (1,2)),
        CONSTRAINT CK_SignInWindows_Attempts CHECK (Attempts BETWEEN 1 AND 30)
    );
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dvld.RenewalRequests') AND name=N'IX_RenewalRequests_License')
    CREATE INDEX IX_RenewalRequests_License ON dvld.RenewalRequests(LicenseId,ApplicationId);
GO

CREATE OR ALTER PROC dvld.BeginSignIn @Username nvarchar(80)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @now datetime2(3)=SYSUTCDATETIME();
    DECLARE @cutoff datetime2(3)=DATEADD(second,-60,@now);
    DECLARE @principal binary(32)=HASHBYTES('SHA2_256',CONVERT(varbinary(256),ORIGINAL_LOGIN()));
    DECLARE @userId int, @account binary(32), @started datetime2(3), @attempts tinyint;
    DECLARE @blocked bit=0;

    BEGIN TRANSACTION;

    SELECT @started=WindowStartedAtUtc,@attempts=Attempts
    FROM dvld.SignInWindows WITH(UPDLOCK,HOLDLOCK) WHERE ScopeType=1 AND ScopeKey=@principal;

    IF @started IS NULL
        INSERT dvld.SignInWindows VALUES(1,@principal,@now,1);
    ELSE IF @started<=@cutoff
        UPDATE dvld.SignInWindows SET WindowStartedAtUtc=@now,Attempts=1 WHERE ScopeType=1 AND ScopeKey=@principal;
    ELSE IF @attempts>=30
        SET @blocked=1;
    ELSE
        UPDATE dvld.SignInWindows SET Attempts=Attempts+1 WHERE ScopeType=1 AND ScopeKey=@principal;

    IF @blocked=0
    BEGIN
        SELECT @userId=UserId FROM dvld.Users WHERE Username=@Username;
        IF @userId IS NOT NULL
        BEGIN
            SET @account=HASHBYTES('SHA2_256',CONVERT(binary(4),@userId));
            SELECT @started=NULL,@attempts=NULL;
            SELECT @started=WindowStartedAtUtc,@attempts=Attempts
            FROM dvld.SignInWindows WITH(UPDLOCK,HOLDLOCK) WHERE ScopeType=2 AND ScopeKey=@account;

            IF @started IS NULL
                INSERT dvld.SignInWindows VALUES(2,@account,@now,1);
            ELSE IF @started<=@cutoff
                UPDATE dvld.SignInWindows SET WindowStartedAtUtc=@now,Attempts=1 WHERE ScopeType=2 AND ScopeKey=@account;
            ELSE IF @attempts>=5
                SET @blocked=1;
            ELSE
                UPDATE dvld.SignInWindows SET Attempts=Attempts+1 WHERE ScopeType=2 AND ScopeKey=@account;
        END;
    END;
    COMMIT TRANSACTION;

    IF @blocked=1
        SELECT @blocked AS Throttled;
    ELSE
        SELECT @blocked AS Throttled,u.UserId,u.IsActive,
            CONVERT(bit,CASE WHEN p.ArchivedAtUtc IS NULL THEN 1 ELSE 0 END) AS PersonAvailable,
            c.PasswordHash,c.PasswordSalt,c.PasswordAlgorithm,c.AlgorithmParameters,c.SessionVersion
        FROM dvld.Users u JOIN dvld.People p ON p.PersonId=u.PersonId
        LEFT JOIN dvld.UserCredentials c ON c.UserId=u.UserId WHERE u.UserId=@userId AND u.Username=@Username;
END;
GO

CREATE OR ALTER PROC dvld.ReadSession @UserId int,@Version uniqueidentifier
AS
BEGIN
    SET NOCOUNT ON;
    SELECT u.UserId,u.PersonId,u.Username,u.IsActive,
        CONVERT(bit,CASE WHEN p.ArchivedAtUtc IS NULL THEN 1 ELSE 0 END) AS PersonAvailable
    FROM dvld.UserCredentials c JOIN dvld.Users u ON u.UserId=c.UserId
    JOIN dvld.People p ON p.PersonId=u.PersonId
    WHERE c.UserId=@UserId AND c.SessionVersion=@Version;
END;
GO

CREATE OR ALTER PROC dvld.ClearSignInFailures @UserId int,@Version uniqueidentifier
AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS(SELECT 1 FROM dvld.UserCredentials WHERE UserId=@UserId AND SessionVersion=@Version)
        DELETE FROM dvld.SignInWindows WHERE ScopeType=2 AND ScopeKey=HASHBYTES('SHA2_256',CONVERT(binary(4),@UserId));
END;
GO

CREATE OR ALTER PROC dvld.WriteCredential
    @UserId int,@Hash varbinary(128),@Salt varbinary(64),@Algorithm varchar(40),@Parameters nvarchar(1000)
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 THROW 51109,'Credential updates require a transaction.',2;
    IF COALESCE(ISJSON(@Parameters),0)<>1
        THROW 51109,'The new credential does not meet the supported storage policy.',3;
    IF COALESCE(@Algorithm,'')<>'PBKDF2-HMAC-SHA256' OR COALESCE(DATALENGTH(@Hash),0)<>32 OR COALESCE(DATALENGTH(@Salt),0)<>32 OR
       COALESCE(TRY_CONVERT(int,JSON_VALUE(@Parameters,'$.iterations')),0) NOT BETWEEN 600000 AND 2000000
        THROW 51109,'The new credential does not meet the supported storage policy.',3;

    UPDATE dvld.UserCredentials WITH(UPDLOCK,SERIALIZABLE)
    SET PasswordHash=@Hash,PasswordSalt=@Salt,PasswordAlgorithm=@Algorithm,AlgorithmParameters=@Parameters,
        ChangedAtUtc=SYSUTCDATETIME(),SessionVersion=NEWID() WHERE UserId=@UserId;
    IF @@ROWCOUNT=0
        INSERT dvld.UserCredentials(UserId,PasswordHash,PasswordSalt,PasswordAlgorithm,AlgorithmParameters)
        VALUES(@UserId,@Hash,@Salt,@Algorithm,@Parameters);

    DELETE FROM dvld.SignInWindows WHERE ScopeType=2 AND ScopeKey=HASHBYTES('SHA2_256',CONVERT(binary(4),@UserId));
END;
GO

CREATE OR ALTER PROC dvld.SetUserActivation @UserId int,@Active bit
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 THROW 51109,'Account activation requires a transaction.',4;
    UPDATE dvld.Users SET IsActive=@Active WHERE UserId=@UserId AND IsActive<>@Active;
    IF @@ROWCOUNT<>0
        UPDATE dvld.UserCredentials SET SessionVersion=NEWID() WHERE UserId=@UserId;
END;
GO

REVOKE EXECUTE ON OBJECT::dvld.ReadCredential FROM dvld_runtime;
REVOKE UPDATE ON OBJECT::dvld.Users(IsActive) FROM dvld_runtime;
GRANT EXECUTE ON OBJECT::dvld.BeginSignIn TO dvld_runtime;
GRANT EXECUTE ON OBJECT::dvld.ReadSession TO dvld_runtime;
GRANT EXECUTE ON OBJECT::dvld.ClearSignInFailures TO dvld_runtime;
GRANT EXECUTE ON OBJECT::dvld.SetUserActivation TO dvld_runtime;

IF NOT EXISTS(SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode='009_QUALITY')
    INSERT dvld.SchemaMigrations(MigrationCode) VALUES('009_QUALITY');
COMMIT TRANSACTION;
PRINT N'009_QUALITY ready.';
GO
