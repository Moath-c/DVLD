IF DB_NAME() <> N'DVLD_Portfolio' OR
   APPLOCK_MODE('public', N'DVLD_Portfolio.deploy', 'Session') <> 'Exclusive'
    THROW 51001, 'Run this stage through Database/Initialize.sql.', 2;

IF EXISTS (SELECT 1 FROM dvld.SchemaMigrations WHERE MigrationCode = '003_REFERENCE')
BEGIN
    PRINT N'003_REFERENCE already applied; existing settings and fees were preserved.';
    RETURN;
END;

BEGIN TRANSACTION;

INSERT dvld.Countries (CountryCode, CountryName) VALUES
    ('JO', N'Jordan'), ('US', N'United States'), ('GB', N'United Kingdom'), ('CA', N'Canada');
INSERT dvld.Currencies (CurrencyCode, CurrencyName, DecimalPlaces) VALUES
    ('USD', N'US dollar', 2), ('JOD', N'Jordanian dinar', 3);

-- The class fee figures come from the project requirements. All other prices are fictional defaults.
INSERT dvld.LicenseClasses (ClassCode, ClassName, MinimumAge, ValidityYears, DefaultIssueFee, CurrencyCode) VALUES
    ('SMALL_MOTORCYCLE', N'Small motorcycle', 18, 5, 15.000, 'USD'),
    ('HEAVY_MOTORCYCLE', N'Heavy motorcycle', 21, 5, 30.000, 'USD'),
    ('ORDINARY_CAR', N'Ordinary car', 18, 10, 20.000, 'USD'),
    ('COMMERCIAL_TAXI', N'Commercial taxi', 21, 10, 200.000, 'USD'),
    ('AGRICULTURAL_VEHICLE', N'Agricultural vehicle', 21, 10, 50.000, 'USD'),
    ('SMALL_MEDIUM_BUS', N'Small/medium bus', 21, 10, 250.000, 'USD'),
    ('HEAVY_VEHICLE', N'Heavy vehicle', 21, 10, 300.000, 'USD');

INSERT dvld.ApplicationTypes (ApplicationTypeCode, ApplicationTypeName, DefaultFee, CurrencyCode) VALUES
    ('FIRST_LOCAL', N'First-time local license', 25.000, 'USD'),
    ('RENEWAL', N'Local license renewal', 20.000, 'USD'),
    ('LOST_REPLACEMENT', N'Lost license replacement', 15.000, 'USD'),
    ('DAMAGED_REPLACEMENT', N'Damaged license replacement', 12.000, 'USD'),
    ('INTERNATIONAL', N'International license', 35.000, 'USD'),
    ('RELEASE', N'Release detained license', 10.000, 'USD');

INSERT dvld.TestTypes (TestTypeCode, TestTypeName, DefaultFee, CurrencyCode) VALUES
    ('VISION', N'Vision', 8.000, 'USD'), ('WRITTEN', N'Written', 12.000, 'USD'), ('PRACTICAL', N'Practical', 20.000, 'USD');

INSERT dvld.ApplicationTypeTests (ApplicationTypeCode, TestTypeCode, SequenceNumber) VALUES
    ('FIRST_LOCAL', 'VISION', 1), ('FIRST_LOCAL', 'WRITTEN', 2), ('FIRST_LOCAL', 'PRACTICAL', 3),
    ('RENEWAL', 'VISION', 1);

INSERT dvld.Roles (RoleCode, RoleName) VALUES
    ('ADMINISTRATOR', N'Administrator'), ('SERVICE_CLERK', N'Service clerk'),
    ('EXAMINER', N'Examiner'), ('AUDITOR', N'Auditor');

INSERT dvld.Permissions (PermissionCode, PermissionName) VALUES
    ('MANAGE_PEOPLE', N'Manage people'), ('MANAGE_ACCOUNTS', N'Manage accounts'),
    ('PROCESS_APPLICATIONS', N'Process applications'), ('RECORD_TESTS', N'Record tests'),
    ('ISSUE_LICENSES', N'Issue licenses'), ('VIEW_AUDIT', N'View audit history'),
    ('MANAGE_SETTINGS', N'Manage system settings');

INSERT dvld.RolePermissions (RoleId, PermissionId)
SELECT r.RoleId, p.PermissionId
FROM dvld.Roles r CROSS JOIN dvld.Permissions p
WHERE r.RoleCode = 'ADMINISTRATOR'
   OR (r.RoleCode = 'SERVICE_CLERK' AND p.PermissionCode IN ('MANAGE_PEOPLE','PROCESS_APPLICATIONS','ISSUE_LICENSES'))
   OR (r.RoleCode = 'EXAMINER' AND p.PermissionCode = 'RECORD_TESTS')
   OR (r.RoleCode = 'AUDITOR' AND p.PermissionCode = 'VIEW_AUDIT');

INSERT dvld.SystemSettings (SettingsId, OfficeName, DefaultCurrencyCode, InternationalValidityYears, RecentActivityLimit, ShowSuccessDialogs)
VALUES (1, N'Central Service Office', 'USD', 1, 6, 1);

INSERT dvld.SchemaMigrations (MigrationCode) VALUES ('003_REFERENCE');
COMMIT TRANSACTION;
PRINT N'003_REFERENCE applied.';
GO
