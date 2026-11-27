:ON ERROR EXIT
USE [DVLD_Portfolio];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() NOT LIKE 'DVLD[_]Portfolio[_]Phase4Test[_]%'
    THROW 51800, 'Country catalog verification requires an isolated database created by Tests/Run.ps1.', 1;

DECLARE @catalog nvarchar(max);
SELECT @catalog = STRING_AGG(CONVERT(nvarchar(max), CountryCode) + N'=' + CountryName, NCHAR(10))
    WITHIN GROUP (ORDER BY CountryCode COLLATE Latin1_General_100_BIN2)
FROM dvld.Countries;
IF (SELECT COUNT(*) FROM dvld.Countries) <> 249
    OR HASHBYTES('SHA2_256', @catalog) <> 0x28097DF57992143DE4FBAD31CE2BA42C21D80FE8628EEF17146DEF19955E8F83
    THROW 51801, 'Fresh setup differs from the pinned CLDR 49 country catalog.', 1;
PRINT 'PASS CLDR 1 - Fresh setup contains the exact 249 CLDR code and label pairs.';

BEGIN TRANSACTION;
UPDATE dvld.Countries SET CountryName = N'Nepal (existing local label)' WHERE CountryCode = 'NP';
DELETE FROM dvld.Countries WHERE CountryCode = 'BQ';
INSERT dvld.People (NationalNumber, FullName, BirthDate, CountryCode)
VALUES (N'QA-CLDR-LINK', N'Country migration fixture', '19800101', 'NP');

SELECT CountryCode, CountryName INTO #ExistingCountries FROM dvld.Countries;
SELECT PersonId, NationalNumber, FullName, BirthDate, CountryCode INTO #ExistingPeople FROM dvld.People;
SELECT AppliedAtUtc INTO #ExistingMigration
FROM dvld.SchemaMigrations WHERE MigrationCode = '010_ISO_COUNTRIES';
GO
:r Database/10_iso_countries.sql
:r Database/10_iso_countries.sql

IF (SELECT COUNT(*) FROM dvld.Countries) <> 249 OR NOT EXISTS
    (SELECT 1 FROM dvld.Countries WHERE CountryCode = 'BQ' AND CountryName = N'Caribbean Netherlands')
    THROW 51802, 'Country migration did not restore the missing CLDR entry exactly once.', 1;
PRINT 'PASS CLDR 2 - Replay inserts a missing code once.';

IF EXISTS (
    SELECT CountryCode, CountryName COLLATE Latin1_General_100_BIN2 FROM #ExistingCountries
    EXCEPT
    SELECT CountryCode, CountryName COLLATE Latin1_General_100_BIN2 FROM dvld.Countries
)
    THROW 51803, 'Replay altered an existing country key or label.', 1;
PRINT 'PASS CLDR 3 - Replay preserves all existing country keys and labels.';

IF NOT EXISTS (
    SELECT 1 FROM #ExistingPeople p JOIN dvld.Countries c ON c.CountryCode = p.CountryCode
    WHERE p.NationalNumber = N'QA-CLDR-LINK' AND c.CountryName = N'Nepal (existing local label)'
) OR EXISTS (
    SELECT PersonId, NationalNumber, FullName, BirthDate, CountryCode FROM #ExistingPeople
    EXCEPT
    SELECT PersonId, NationalNumber, FullName, BirthDate, CountryCode FROM dvld.People
)
    THROW 51804, 'Replay altered an existing person or its country relationship.', 1;
PRINT 'PASS CLDR 4 - Replay preserves people and country relationships.';

IF (SELECT COUNT(*) FROM dvld.SchemaMigrations WHERE MigrationCode = '010_ISO_COUNTRIES') <> 1
    OR NOT EXISTS (
        SELECT 1 FROM #ExistingMigration e JOIN dvld.SchemaMigrations m ON m.AppliedAtUtc = e.AppliedAtUtc
        WHERE m.MigrationCode = '010_ISO_COUNTRIES'
    )
    THROW 51805, 'Replay altered the country migration ledger.', 1;
PRINT 'PASS CLDR 5 - Replay preserves the original migration timestamp.';
ROLLBACK TRANSACTION;
GO
