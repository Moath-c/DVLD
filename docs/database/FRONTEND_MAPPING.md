# Frontend mapping

This document records the mapping from the Phase 1 frontend to the Phase 2 schema. See [Phase 3 integration](../backend/INTEGRATION.md) for the implemented behavior and schema additions. The Phase 1 fictional records were not migrated.

| Frontend feature | Phase 2 storage/read model | Phase 3 adaptation |
| --- | --- | --- |
| Sign in and My Profile | `Users`, `People`, `UserCredentials`, `UserRoles`, `RolePermissions` | Require an active user with a provisioned credential. Set authenticated actor IDs. The Phase 1 `demo/demo` screen shortcut has no SQL credential. Handle Remember me through an approved session mechanism if needed. |
| People list and person picker | `People`, optional `Countries` | Map `Name` to `FullName`, `Address` to `MailingAddress`, and photo bytes to `ProfilePhoto`. Exclude archived people from picker, add country selection if needed, and archive linked records. |
| Users and roles | `Users`, `UserRoles`, `Roles`, `RolePermissions`, `Permissions` | The mock user has one role. Choose multi-role editing or an explicit single-role policy in the UI. Query effective permissions through the joins. Apply credential updates through a restricted service. |
| Dashboard | `reporting.vw_Dashboard`, `vw_AuditHistory`, `SystemSettings` | Query counts and order recent activity by `OccurredAtUtc DESC, AuditLogId DESC`. Apply the configured limit. |
| Applications and fees | `Applications`, `ApplicationTypes`, `ApplicationStatusHistory`, `LocalDrivingLicenseApplications`, `vw_Applications` | Use stable service codes. Capture current fee/currency with each request. Show current status and retain history. Close upcoming or overdue open appointments when cancelling. |
| Tests and retakes | `ApplicationTypeTests`, `TestTypes`, `TestAppointments`, `Tests`, `vw_TestHistory`, `vw_ApplicationTestProgress` | Use `VISION`, `WRITTEN`, `PRACTICAL`. Schedule a separate attempt for a failed retake. Record actual test time. The SQL status for a cancelled appointment can be displayed as **Closed** where Phase 1 used that term. |
| Drivers | `Drivers`, `vw_Drivers`, `vw_LocalLicenseHistory`, `vw_InternationalLicenseHistory` | Create one driver record on first issue and reuse it for additional classes. Search by driver ID or the linked person's national number. |
| Local licenses | `Licenses`, `LicenseClasses`, `Applications`, `vw_LocalLicenseHistory` | Read issuance and class separately. Use unsuperseded plus dates and hold status for eligibility. Renewal adds an application and a passed Vision result. Replacement follows the current issue and preserves expiration. |
| International | `InternationalLicenses`, qualifying `Licenses`, `Applications`, `vw_InternationalLicenseHistory` | Filter eligible ordinary car licenses. Carry the previous international ID when one exists and prevent overlapping issue dates. |
| Detention and release | `DetainedLicenses`, `Licenses`, `Applications`, `vw_DetentionHistory` | Show the fine and release application fee separately, with currency. Release fills the actor, time, and matching application in one transaction. |
| Reports and activity | `vw_ApplicationStatistics`, `vw_LicenseStatistics`, `vw_TestStatistics`, `vw_AuditHistory` | Choose the appropriate report role. Capture service-level audit events with the authenticated actor and a stable affected entity key. |
| System settings | `SystemSettings`, `Currencies`, `LicenseClasses`, `ApplicationTypes`, `TestTypes` | Treat the singleton as office defaults. Use currency codes and fractional precision from SQL. Fee changes affect future records. |

## Canonical classes and mapping decisions

| Canonical class code | Class | Minimum age | Validity (years) | Seeded fee (USD) | Phase 1 mapping |
| --- | --- | ---: | ---: | ---: | --- |
| `SMALL_MOTORCYCLE` | Small motorcycle | 18 | 5 | 15 | A is ambiguous. Determine the intended motorcycle category before choosing. |
| `HEAVY_MOTORCYCLE` | Heavy motorcycle | 21 | 5 | 30 | A is ambiguous. Determine the intended motorcycle category before choosing. |
| `ORDINARY_CAR` | Ordinary car | 18 | 10 | 20 | B (Passenger vehicle) is a candidate. The Phase 1 mock used five years and JOD; these values are historical demo labels only. |
| `COMMERCIAL_TAXI` | Commercial taxi | 21 | 10 | 200 | No explicit mock counterpart. |
| `AGRICULTURAL_VEHICLE` | Agricultural vehicle | 21 | 10 | 50 | No explicit mock counterpart. |
| `SMALL_MEDIUM_BUS` | Small/medium bus | 21 | 10 | 250 | No explicit mock counterpart. Do not infer this class from the general heavy label. |
| `HEAVY_VEHICLE` | Heavy vehicle | 21 | 10 | 300 | C (Heavy vehicle) is a candidate by name. Confirm class eligibility before mapping any imported data. |

The values describe the portfolio requirements and are fictional. Use `LicenseClassId` for references, stable codes for application behavior, and localized display names for the UI. There is no exchange rate or implied conversion from the Phase 1 JOD amounts. Format USD and JOD according to their catalog precision. For the Phase 1 service total, sum application and issuance fees only when their currencies agree.

The Phase 1 demo permitted immediate results for future appointments, allowed any active class for international issuance, renewed without a test, and used one role per account. Phase 3 must reconcile those screens with actual appointment timing, the ordinary-car eligibility rule, renewal vision verification, and the chosen role editor behavior.
