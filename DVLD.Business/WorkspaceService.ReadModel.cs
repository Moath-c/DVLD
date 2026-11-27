using System;
using System.Collections.Generic;
using System.Linq;
using DVLD.DataAccess;

namespace DVLD.Business
{
    public sealed partial class WorkspaceService
    {
        public void Reload()
        {
            ReadSession((repo, actor) =>
            {
                int userId = actor.Get<int>("UserId");
                var assignments = repo.UserRoles().ToLookup(row => row.Get<int>("UserId"),r => r.Get<string>("RoleCode"));
                var rights = repo.RolePermissions().ToLookup(r => r.Get<string>("RoleCode"));
                var assigned = assignments[userId].ToArray();
                capabilities = new HashSet<string>(assigned.SelectMany(role => rights[role]).Select(r => r.Get<string>("PermissionCode")),StringComparer.Ordinal);
                var roles = repo.Roles().Select(r =>
                {
                    string code = r.Get<string>("RoleCode");
                    return new UserRole(code,r.Get<string>("RoleName"),rights[code].Select(p => p.Get<string>("PermissionName")).ToArray());
                }).OrderBy(role => role.Name).ToArray();
                var names = roles.ToDictionary(role=>role.Code,role=>role.Name);
                CurrentUser = MapUser(actor,assigned,names);
                Roles = Can(ManageAccounts) ? roles : roles.Where(role => assigned.Contains(role.Code)).ToArray();
                PermissionNames = Can(ManageAccounts)
                    ? repo.Permissions().Select(r=>r.Get<string>("PermissionName")).OrderBy(name=>name).ToArray() : [];

                var settings = repo.Settings() ?? throw new BusinessException("Office settings have not been initialized.");
                Settings = new OfficeSettings
                {
                    OfficeName=settings.Get<string>("OfficeName"), Currency=settings.Get<string>("DefaultCurrencyCode"),
                    InternationalYears=settings.Get<int>("InternationalValidityYears"), RecentActivityLimit=settings.Get<int>("RecentActivityLimit"),
                    ShowSuccessDialogs=settings.Get<bool>("ShowSuccessDialogs")
                };
                currencies = repo.Currencies().ToDictionary(r=>r.Get<string>("CurrencyCode"),r=>r.Get<int>("DecimalPlaces"));
                Countries = repo.Countries().Select(r=>new CountryOption(r.Get<string>("CountryCode"),r.Get<string>("CountryName"))).ToArray();
                var dash = repo.Dashboard();
                DashboardCounts = new[] {"TotalPeople","TotalDrivers","ActiveLocalLicenses","PendingApplications","UpcomingTests","DetainedLicenses"}.Select(dash.Get<int>).ToArray();

                if (Can(ViewAudit))
                {
                    var counts = new Dictionary<string,int>();
                    foreach (var r in repo.ApplicationStatistics()) counts["App."+r.Get<string>("StatusCode")] = r.Get<int>("Total");
                    foreach (var r in repo.LicenseStatistics())
                    {
                        string kind=r.Get<string>("LicenseKind");
                        if (kind=="International") counts["International"]=counts.TryGetValue(kind,out int prior) ? prior+r.Get<int>("LicenseCount") : r.Get<int>("LicenseCount");
                        else counts["Local."+r.Get<string>("LicenseStatus")]=r.Get<int>("LicenseCount");
                    }
                    foreach (var r in repo.TestStatistics()) counts["Test."+r.Get<string>("DisplayStatus")]=r.Get<int>("Total");
                    reportCounts=counts;
                }
                else
                {
                    reportCounts=new Dictionary<string,int>();
                }

                peopleById.Clear();
                users = Can(ManageAccounts) ? repo.Users().Select(r=>MapUser(r,assignments[r.Get<int>("UserId")].ToArray(),names)).ToArray() : [];
                ApplicationTypes = repo.ApplicationTypes().Select(r=>new ServiceType(r.Get<string>("ApplicationTypeCode"),
                    r.Get<string>("ApplicationTypeName"),r.Get<decimal>("DefaultFee"),r.Get<string>("CurrencyCode")) { Active=r.Get<bool>("IsActive") }).ToArray();
                TestTypes = repo.TestTypes().Select(r=>new ServiceType(r.Get<string>("TestTypeCode"),
                    r.Get<string>("TestTypeName"),r.Get<decimal>("DefaultFee"),r.Get<string>("CurrencyCode"))).ToArray();
                Classes = repo.Classes().Select(r=>new LicenseClass(r.Get<string>("ClassCode"),r.Get<string>("ClassName"),r.Get<int>("ValidityYears"),r.Get<decimal>("DefaultIssueFee"))
                    { Currency=r.Get<string>("CurrencyCode"),MinimumAge=r.Get<int>("MinimumAge"),Active=r.Get<bool>("IsActive") }).ToArray();
                bool workflow=WorkflowPermissions.Any(Can);
                var appTypes = ApplicationTypes.ToDictionary(t=>t.Code,t=>t.Name);
                stages = repo.TestSteps().GroupBy(r=>r.Get<string>("ApplicationTypeCode")).ToDictionary(g=>g.Key,g=>g.Select(r=>Stage(r.Get<string>("TestTypeCode"))).ToArray());
                applications = null;
                appointments = null;
                drivers = Can(IssueLicenses) ? repo.Drivers().Select(r=>new Driver(r.Get<int>("DriverId"), r.Get<int>("PersonId"), Local(r.Get<DateTime>("RegisteredAtUtc")))).ToArray() : [];
                licenses = Can(IssueLicenses) ? repo.Licenses().Select(r=>new LocalLicense
                {
                    Id=r.Get<int>("LicenseId"),ApplicationId=r.Get<int>("ApplicationId"),DriverId=r.Get<int>("DriverId"),ClassCode=r.Get<string>("ClassCode"),
                    PreviousLicenseId=r.Get<int?>("PreviousLicenseId"),Issued=r.Get<DateTime>("IssuedOn"),Expires=r.Get<DateTime>("ExpiresOn"),
                    Condition=r.Get<string>("LicenseStatus") switch {"Superseded"=>LicenseCondition.Superseded,"Detained"=>LicenseCondition.Detained,_=>LicenseCondition.Current},
                    Reason=appTypes[r.Get<string>("IssueReasonCode")],IssuanceFee=r.Get<decimal>("IssueFee"),Currency=r.Get<string>("IssueCurrencyCode")
                }).ToArray() : [];
                internationalLicenses = Can(IssueLicenses) ? repo.International().Select(r=>new InternationalLicense
                {
                    Id=r.Get<int>("InternationalLicenseId"),ApplicationId=r.Get<int>("ApplicationId"),LocalLicenseId=r.Get<int>("LocalLicenseId"),DriverId=r.Get<int>("DriverId"),
                    PreviousId=r.Get<int?>("PreviousInternationalLicenseId"),Issued=r.Get<DateTime>("IssuedOn"),Expires=r.Get<DateTime>("ExpiresOn"),
                    Replaced=r.Get<DateTime?>("ReplacedAtUtc").HasValue
                }).ToArray() : [];
                detentions = Can(IssueLicenses) ? repo.Detentions().Select(r=>new Detention
                {
                    Id=r.Get<int>("DetentionId"),LicenseId=r.Get<int>("LicenseId"),DetainedOn=Local(r.Get<DateTime>("DetainedAtUtc")),Reason=r.Get<string>("Reason"),
                    Fine=r.Get<decimal>("FineAmount"),Currency=r.Get<string>("FineCurrencyCode"),DetainedBy=r.Get<string>("Detainer"),
                    ReleasedOn=r.Get<DateTime?>("ReleasedAtUtc") is DateTime released ? Local(released) : null,ReleasedBy=r.Get<string>("Releaser"),
                    ReleaseApplicationId=r.Get<int?>("ReleaseApplicationId")
                }).ToArray() : [];
                return true;
            });
        }

        private static LicenseApplication MapApplication(Row r) => new LicenseApplication
        {
            Id=r.Get<int>("ApplicationId"), PersonId=r.Get<int>("PersonId"), ApplicantName=r.Get<string>("FullName"),
            Type=r.Get<string>("ApplicationTypeName"), TypeCode=r.Get<string>("ApplicationTypeCode"), ClassCode=r.Get<string>("ClassCode"),
            Created=Local(r.Get<DateTime>("CreatedAtUtc")), Status=State(r.Get<string>("StatusCode")),
            Fee=r.Get<decimal>("ApplicationFee"), Currency=r.Get<string>("CurrencyCode"),
            Notes=r.Get<string>("Notes"), PredecessorId=r.Get<int?>("RenewalSourceId")
        };

        private static TestAppointment MapAppointment(Row r) => new TestAppointment
        {
            Id=r.Get<int>("AppointmentId"), ApplicationId=r.Get<int>("ApplicationId"), ApplicantName=r.Get<string>("FullName"),
            Stage=Stage(r.Get<string>("TestTypeCode")), ScheduledFor=Local(r.Get<DateTime>("ScheduledAtUtc")),
            Outcome=r.Get<string>("AppointmentStatus") switch
            {
                "CANCELLED"=>TestOutcome.Closed, "RECORDED"=>r.Get<bool>("Passed")?TestOutcome.Passed:TestOutcome.Failed,
                _=>TestOutcome.Scheduled
            },
            Fee=r.Get<decimal>("TestFee"), Currency=r.Get<string>("CurrencyCode"),
            Notes=string.Join(Environment.NewLine,new[]{r.Get<string>("Notes"),r.Get<string>("ResultNotes")}.Where(x=>!string.IsNullOrWhiteSpace(x))),
            PreviousAppointmentId=r.Get<int?>("PreviousAppointmentId"), Score=r.Get<int?>("Score"), Attempt=r.Get<int>("AttemptNumber")
        };

        private static UserAccount MapUser(Row row,string[] assigned,Dictionary<string,string> names) => new UserAccount
        {
            Id=row.Get<int>("UserId"),PersonId=row.Get<int>("PersonId"),Username=row.Get<string>("Username"),Active=row.Get<bool>("IsActive"),
            RoleCodes=assigned,Role=string.Join(", ",assigned.Select(code=>names[code]))
        };

        private static Person MapPerson(Row r) => new Person
        {
            Id=r.Get<int>("PersonId"),NationalNumber=r.Get<string>("NationalNumber"),Name=r.Get<string>("FullName"),
            BirthDate=r.Get<DateTime>("BirthDate"),Country=r.Get<string>("CountryCode"),Phone=r.Get<string>("Phone"),Email=r.Get<string>("Email"),
            Address=r.Get<string>("MailingAddress"),HasPhoto=r.Get<bool>("HasPhoto"),Archived=r.Get<DateTime?>("ArchivedAtUtc").HasValue
        };

    }
}
