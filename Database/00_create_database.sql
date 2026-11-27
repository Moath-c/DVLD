USE [master];
GO
SET NOCOUNT ON;

IF NOT EXISTS (SELECT 1 FROM sys.configurations WHERE name = N'nested triggers' AND value_in_use = 1)
    THROW 51003, 'DVLD requires SQL Server nested triggers to be enabled.', 1;

DECLARE @lockResult int;
EXEC @lockResult = sys.sp_getapplock
    @Resource = N'DVLD_Portfolio.create.v1', @LockMode = 'Exclusive',
    @LockOwner = 'Session', @LockTimeout = 15000;
IF @lockResult < 0
    THROW 51000, 'Could not acquire the database creation lock.', 1;

IF DB_ID(N'DVLD_Portfolio') IS NULL
BEGIN
    EXEC(N'CREATE DATABASE [DVLD_Portfolio];');
    EXEC [DVLD_Portfolio].sys.sp_addextendedproperty
        @name = N'DVLD.Portfolio.Owner', @value = N'DVLD Portfolio v1';
    PRINT N'Created DVLD_Portfolio.';
END;

EXEC sys.sp_releaseapplock @Resource = N'DVLD_Portfolio.create.v1', @LockOwner = 'Session';
GO
USE [DVLD_Portfolio];
GO
IF NOT EXISTS
(
    SELECT 1 FROM sys.extended_properties
    WHERE class = 0 AND name = N'DVLD.Portfolio.Owner'
      AND CONVERT(nvarchar(100), value) = N'DVLD Portfolio v1'
)
    THROW 51001, 'DVLD_Portfolio exists without the project marker. Setup stopped without changing it.', 1;

DECLARE @lockResult int;
EXEC @lockResult = sys.sp_getapplock
    @Resource = N'DVLD_Portfolio.deploy', @LockMode = 'Exclusive',
    @LockOwner = 'Session', @LockTimeout = 15000;
IF @lockResult < 0
    THROW 51000, 'Could not acquire the schema deployment lock.', 2;
GO
