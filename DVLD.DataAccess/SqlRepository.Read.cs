using System.Collections.Generic;

namespace DVLD.DataAccess
{
    public sealed partial class SqlRepository
    {
        public List<Row> People() => Query("""
            SELECT PersonId,NationalNumber,FullName,BirthDate,CountryCode,Phone,Email,MailingAddress,ArchivedAtUtc,
                   CONVERT(bit, CASE WHEN ProfilePhoto IS NULL THEN 0 ELSE 1 END) AS HasPhoto
            FROM dvld.People
            """);
        public byte[] Photo(int person) => One("SELECT ProfilePhoto FROM dvld.People WHERE PersonId=@person", Id("person",person))?.Get<byte[]>("ProfilePhoto");
        public List<Row> Countries() => Query("SELECT CountryCode, CountryName FROM dvld.Countries ORDER BY CountryName");
        public List<Row> Currencies() => Query("SELECT CurrencyCode, DecimalPlaces FROM dvld.Currencies ORDER BY CurrencyCode");
        public List<Row> Users() => Query("SELECT UserId, PersonId, Username, IsActive FROM dvld.Users");
        public List<Row> Roles() => Query("SELECT RoleId, RoleCode, RoleName FROM dvld.Roles");
        public List<Row> UserRoles() => Query("SELECT UserId, r.RoleCode FROM dvld.UserRoles ur JOIN dvld.Roles r ON r.RoleId=ur.RoleId");
        public List<Row> Permissions() => Query("SELECT PermissionCode, PermissionName FROM dvld.Permissions");
        public List<Row> RolePermissions() => Query("""
            SELECT r.RoleCode,p.PermissionCode,p.PermissionName FROM dvld.RolePermissions rp
            JOIN dvld.Roles r ON r.RoleId=rp.RoleId JOIN dvld.Permissions p ON p.PermissionId=rp.PermissionId
            """);
        public List<Row> Applications() => Query("""
            SELECT v.ApplicationId,v.PersonId,v.ApplicationTypeCode,v.ApplicationTypeName,v.ClassCode,v.FullName,
                   v.StatusCode,v.CreatedAtUtc,v.ApplicationFee,v.CurrencyCode,a.Notes,r.LicenseId AS RenewalSourceId
            FROM reporting.vw_Applications v JOIN dvld.Applications a ON a.ApplicationId=v.ApplicationId
            LEFT JOIN dvld.RenewalRequests r ON r.ApplicationId=v.ApplicationId
            """);
        public List<Row> ApplicationTypes() => Query("SELECT ApplicationTypeCode,ApplicationTypeName,DefaultFee,CurrencyCode,IsActive FROM dvld.ApplicationTypes");
        public List<Row> StatusHistory(int application) => Query("""
            SELECT StatusCode,ChangedAtUtc,u.Username FROM dvld.ApplicationStatusHistory h
            JOIN dvld.Users u ON u.UserId=h.ChangedByUserId WHERE ApplicationId=@app
            ORDER BY ChangedAtUtc,StatusHistoryId
            """, Id("app",application));
        public List<Row> Classes() => Query("SELECT LicenseClassId,ClassCode,ClassName,MinimumAge,ValidityYears,DefaultIssueFee,CurrencyCode,IsActive FROM dvld.LicenseClasses ORDER BY LicenseClassId");
        public List<Row> TestTypes() => Query("SELECT TestTypeCode,TestTypeName,DefaultFee,CurrencyCode FROM dvld.TestTypes");
        public List<Row> TestSteps() => Query("SELECT ApplicationTypeCode,TestTypeCode FROM dvld.ApplicationTypeTests ORDER BY ApplicationTypeCode,SequenceNumber");
        public List<Row> TestHistory() => Query("""
            SELECT v.AppointmentId,v.ApplicationId,v.TestTypeCode,v.AttemptNumber,v.PreviousAppointmentId,v.ScheduledAtUtc,v.FullName,
                   v.AppointmentStatus,v.Passed,v.TestFee,v.CurrencyCode,t.Notes,r.Score,r.ResultNotes
            FROM reporting.vw_TestHistory v JOIN dvld.TestAppointments t ON t.AppointmentId=v.AppointmentId
            LEFT JOIN dvld.Tests r ON r.AppointmentId=v.AppointmentId
            """);
        public List<Row> Drivers() => Query("SELECT DriverId, PersonId, RegisteredAtUtc FROM reporting.vw_Drivers");
        public List<Row> Licenses() => Query("""
            SELECT LicenseId,ApplicationId,DriverId,ClassCode,IssuedOn,ExpiresOn,PreviousLicenseId,
                   IssueReasonCode,IssueFee,IssueCurrencyCode,LicenseStatus FROM reporting.vw_LocalLicenseHistory
            """);
        public List<Row> International() => Query("""
            SELECT v.InternationalLicenseId,v.LocalLicenseId,v.DriverId,v.ApplicationId,v.PreviousInternationalLicenseId,
                   v.IssuedOn,v.ExpiresOn,i.ReplacedAtUtc
            FROM reporting.vw_InternationalLicenseHistory v JOIN dvld.InternationalLicenses i ON i.InternationalLicenseId=v.InternationalLicenseId
            """);
        public List<Row> Detentions() => Query("""
            SELECT d.DetentionId,d.LicenseId,d.DetainedAtUtc,d.Reason,d.FineAmount,d.FineCurrencyCode,
                   u.Username AS Detainer,d.ReleasedAtUtc,r.Username AS Releaser,d.ReleaseApplicationId
            FROM reporting.vw_DetentionHistory d JOIN dvld.Users u ON u.UserId=d.DetainedByUserId
            LEFT JOIN dvld.Users r ON r.UserId=d.ReleasedByUserId
            """);
        public List<Row> Activity() => Query("""
            SELECT OccurredAtUtc,ActorName,ActionCode,EntityType,EntityKey,Details
            FROM reporting.vw_AuditHistory ORDER BY OccurredAtUtc DESC,AuditLogId DESC
            """);
        public Row Settings() => One("SELECT OfficeName,DefaultCurrencyCode,InternationalValidityYears,RecentActivityLimit,ShowSuccessDialogs FROM dvld.SystemSettings WHERE SettingsId=1");
        public Row Dashboard() => One("SELECT TotalPeople,TotalDrivers,ActiveLocalLicenses,PendingApplications,UpcomingTests,DetainedLicenses FROM reporting.vw_Dashboard");
        public List<Row> ApplicationStatistics() => Query("SELECT StatusCode,SUM(ApplicationCount) AS Total FROM reporting.vw_ApplicationStatistics GROUP BY StatusCode");
        public List<Row> LicenseStatistics() => Query("SELECT LicenseKind,LicenseStatus,LicenseCount FROM reporting.vw_LicenseStatistics");
        public List<Row> TestStatistics() => Query("SELECT DisplayStatus,SUM(TestCount) AS Total FROM reporting.vw_TestStatistics GROUP BY DisplayStatus");
    }
}
