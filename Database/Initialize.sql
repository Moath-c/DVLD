:ON ERROR EXIT
:r Database/00_create_database.sql
:r Database/01_schema.sql
:r Database/02_integrity.sql
:r Database/03_reference_data.sql
:r Database/04_views_and_access.sql
PRINT N'DVLD_Portfolio schema and reference data are ready.';
GO
