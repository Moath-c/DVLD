# DVLD database relationships

The application is the common parent for services. First-time applications also have a local driving application row. Tests attach directly to the common parent so renewal can use the same appointment and result tables. The audit target is stored as a type and key so historical audit entries can describe several entity types.

```mermaid
erDiagram
    COUNTRIES o|--o{ PEOPLE : "optional country"
    PEOPLE ||--o| USERS : "account"
    PEOPLE ||--o| DRIVERS : "driver registration"
    PEOPLE ||--o{ APPLICATIONS : "applicant"
    USERS ||--o| USER_CREDENTIALS : "credential"
    USERS ||--o{ USER_ROLES : "holds"
    ROLES ||--o{ USER_ROLES : "assigned"
    ROLES ||--o{ ROLE_PERMISSIONS : "grants"
    PERMISSIONS ||--o{ ROLE_PERMISSIONS : "assigned"
    USERS ||--o{ APPLICATIONS : "created or changed"
    APPLICATION_TYPES ||--o{ APPLICATIONS : "service"
    LICENSE_CLASSES ||--o{ APPLICATIONS : "requested class"
    APPLICATION_TYPES ||--o{ APPLICATION_TYPE_TESTS : "requires"
    TEST_TYPES ||--o{ APPLICATION_TYPE_TESTS : "ordered stage"
    APPLICATIONS ||--o{ APPLICATION_STATUS_HISTORY : "transitions"
    USERS ||--o{ APPLICATION_STATUS_HISTORY : "status actor"
    APPLICATIONS ||--o| LOCAL_DRIVING_LICENSE_APPLICATIONS : "first-time subtype"
    APPLICATIONS ||--o{ TEST_APPOINTMENTS : "appointments"
    TEST_TYPES ||--o{ TEST_APPOINTMENTS : "test stage"
    TEST_APPOINTMENTS o|--o| TEST_APPOINTMENTS : "previous attempt"
    TEST_APPOINTMENTS ||--o| TESTS : "result"
    USERS ||--o{ TEST_APPOINTMENTS : "booked by"
    USERS ||--o{ TESTS : "recorded by"
    APPLICATIONS ||--o| LICENSES : "local issue"
    DRIVERS ||--o{ LICENSES : "holder"
    LICENSE_CLASSES ||--o{ LICENSES : "issued class"
    LICENSES o|--o| LICENSES : "previous issue"
    LICENSES ||--o{ INTERNATIONAL_LICENSES : "qualifying local issue"
    APPLICATIONS ||--o| INTERNATIONAL_LICENSES : "international issue"
    INTERNATIONAL_LICENSES o|--o| INTERNATIONAL_LICENSES : "previous international issue"
    LICENSES ||--o{ DETAINED_LICENSES : "hold history"
    APPLICATIONS o|--o| DETAINED_LICENSES : "release application"
    USERS ||--o{ DETAINED_LICENSES : "detained by"
    USERS o|--o{ DETAINED_LICENSES : "released by"
    USERS o|--o{ AUDIT_LOGS : "optional user actor"
    CURRENCIES ||--o{ APPLICATION_TYPES : "configured currency"
    CURRENCIES ||--o{ LICENSE_CLASSES : "configured currency"
    CURRENCIES ||--o{ TEST_TYPES : "configured currency"
    CURRENCIES ||--o{ APPLICATIONS : "fee currency"
    CURRENCIES ||--o{ TEST_APPOINTMENTS : "fee currency"
    CURRENCIES ||--o{ LICENSES : "fee currency"
    CURRENCIES ||--o{ DETAINED_LICENSES : "fine currency"
    CURRENCIES ||--o| SYSTEM_SETTINGS : "office default currency"

    SCHEMA_MIGRATIONS {
        varchar MigrationCode PK
        datetime2 AppliedAtUtc
    }
```

`SchemaMigrations` is independent of application data. `SystemSettings` has one row. A license issue, international issue, and release all use an application ID, with service-specific triggers enforcing the correct relationship. Only the qualifying local license supplies the driver for international history.
