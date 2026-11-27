using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DVLD.DataAccess;

namespace DVLD.Business
{
    public sealed partial class WorkspaceService
    {
        public const string FirstTime = "FIRST_LOCAL";
        public const string Renewal = "RENEWAL";
        public const string International = "INTERNATIONAL";
        public const string ReleaseService = "RELEASE";
        public const string ManagePeople = "MANAGE_PEOPLE";
        public const string ManageAccounts = "MANAGE_ACCOUNTS";
        public const string ProcessApplications = "PROCESS_APPLICATIONS";
        public const string RecordTests = "RECORD_TESTS";
        public const string IssueLicenses = "ISSUE_LICENSES";
        public const string ViewAudit = "VIEW_AUDIT";
        public const string ManageSettings = "MANAGE_SETTINGS";
        private const string Administrator = "ADMINISTRATOR";
        private static readonly string[] OperationalPermissions = [ManagePeople, ManageAccounts, ProcessApplications, RecordTests, IssueLicenses];
        private static readonly string[] WorkflowPermissions = [ProcessApplications, RecordTests, IssueLicenses];

        private readonly SqlDatabase database;
        private int? actorId;
        private Guid? sessionVersion;
        private HashSet<string> capabilities = new HashSet<string>(StringComparer.Ordinal);
        private Dictionary<int, Person> peopleById = new Dictionary<int, Person>();
        private Dictionary<string, TestStage[]> stages = new Dictionary<string, TestStage[]>();
        private Dictionary<string, int> currencies = new Dictionary<string, int>();

        public UserAccount CurrentUser { get; private set; }
        public OfficeSettings Settings { get; private set; }
        public IReadOnlyList<Person> People => !actorId.HasValue ? [] :
            ReadSession<IReadOnlyList<Person>>((repo, actor) => IsAuthorized(repo,actor,OperationalPermissions)
                ? repo.People().Select(MapPerson).Where(person=>!person.Archived).ToArray()
                : new[]{MapPerson(Found(repo.PersonSummary(actor.Get<int>("PersonId")),"The profile is unavailable."))});
        private IReadOnlyList<UserAccount> users = [];
        public IReadOnlyList<UserAccount> Users => Can(ManageAccounts) ? ReadAllowed(ManageAccounts, () => users) : [];
        public IReadOnlyList<UserRole> Roles { get; private set; } = [];
        public IReadOnlyList<string> PermissionNames { get; private set; } = [];
        public IReadOnlyList<ServiceType> ApplicationTypes { get; private set; } = [];
        public IReadOnlyList<ServiceType> TestTypes { get; private set; } = [];
        public IReadOnlyList<LicenseClass> Classes { get; private set; } = [];
        private IReadOnlyList<LicenseApplication> applications = [];
        private IReadOnlyList<TestAppointment> appointments = [];
        private IReadOnlyList<Driver> drivers = [];
        private IReadOnlyList<LocalLicense> licenses = [];
        private IReadOnlyList<InternationalLicense> internationalLicenses = [];
        private IReadOnlyList<Detention> detentions = [];
        public IReadOnlyList<LicenseApplication> Applications => WorkflowPermissions.Any(Can)
            ? ReadAny(WorkflowPermissions, repo=>applications??=repo.Applications().Select(MapApplication).ToArray()) : [];
        public IReadOnlyList<TestAppointment> Appointments => WorkflowPermissions.Any(Can)
            ? ReadAny(WorkflowPermissions, repo=>appointments??=repo.TestHistory().Select(MapAppointment).ToArray()) : [];
        public IReadOnlyList<Driver> Drivers => Can(IssueLicenses) ? ReadAllowed(IssueLicenses, () => drivers) : [];
        public IReadOnlyList<LocalLicense> Licenses => Can(IssueLicenses) ? ReadAllowed(IssueLicenses, () => licenses) : [];
        public IReadOnlyList<InternationalLicense> InternationalLicenses => Can(IssueLicenses) ? ReadAllowed(IssueLicenses, () => internationalLicenses) : [];
        public IReadOnlyList<Detention> Detentions => Can(IssueLicenses) ? ReadAllowed(IssueLicenses, () => detentions) : [];
        public IReadOnlyList<Activity> Activity => Can(ViewAudit)
            ? ReadAny<IReadOnlyList<Activity>>([ViewAudit], repo=>repo.Activity().Select(MapActivity).ToArray()) : [];
        public IReadOnlyList<CountryOption> Countries { get; private set; } = [];
        public IReadOnlyList<string> Currencies => currencies.Keys.OrderBy(code => code).ToArray();
        public int[] DashboardCounts { get; private set; } = [];
        private IReadOnlyDictionary<string, int> reportCounts = new Dictionary<string, int>();

        public WorkspaceService(string connectionString)
        {
            database = Translate(() => new SqlDatabase(connectionString));
        }

        internal WorkspaceService(SqlDatabase database)
        {
            this.database = database;
        }

        public bool Can(string permission) => actorId.HasValue && capabilities.Contains(permission);

        private static T Translate<T>(Func<T> action)
        {
            try { return action(); }
            catch (DatabaseException failure)
            {
                string message = failure.Number switch
                {
                    2601 or 2627 => "A record with these details already exists, or another operator completed this action.",
                    547 => "The change conflicts with a related record or a required value.",
                    1205 or 1222 or -2 => "The database is busy. Refresh the records and retry.",
                    229 => "This Windows account lacks the database permissions required for the operation.",
                    >= 51101 and <= 51112 => failure.Message,
                    _ when failure.InnerException == null => failure.Message,
                    _ => "DVLD could not complete the database operation. Check the SQL Server connection and backend setup."
                };
                throw new BusinessException(message);
            }
        }

        private T Read<T>(Func<SqlRepository,T> action) => Translate(() => database.Read(action));

        private T ReadSession<T>(Func<SqlRepository, Row, T> action) => Translate(() => database.Write(repo =>
        {
            repo.AccountLock(exclusive: false);
            return action(repo, RequireActor(repo));
        }));

        private T ReadAllowed<T>(string permission, Func<T> read) => ReadSession((repo, actor) =>
        {
            Require(repo.HasPermission(actor.Get<int>("UserId"), permission), "Your role does not permit access to this information.");
            return read();
        });

        private T ReadAny<T>(string[] permitted, Func<T> read) => ReadSession((repo, actor) =>
        {
            Require(IsAuthorized(repo, actor, permitted), "Your role does not permit access to this information.");
            return read();
        });

        private T ReadAny<T>(string[] permitted, Func<SqlRepository,T> read) => ReadSession((repo,actor)=>
        {
            Require(IsAuthorized(repo,actor,permitted),"Your role does not permit access to this information.");
            return read(repo);
        });

        private static bool IsAuthorized(SqlRepository repo, Row actor, string[] permitted) =>
            repo.EffectivePermissions(actor.Get<int>("UserId")).Any(row => permitted.Contains(row.Get<string>("PermissionCode")));

        public void DemandRead(string permission)
        {
            if (permission == null) ReadSession((_, _) => true);
            else ReadAllowed(permission, () => true);
        }

        public bool AuthorizationChanged() => ReadSession((repo, actor) =>
            !capabilities.SetEquals(repo.EffectivePermissions(actor.Get<int>("UserId")).Select(r => r.Get<string>("PermissionCode"))));

        private T Write<T>(string permission, Func<SqlRepository,Row,T> action)
        {
            return Translate(() => database.Write(repo =>
            {
                repo.AccountLock(permission == ManageAccounts);
                var actor = RequireActor(repo);
                Require(repo.HasPermission(actor.Get<int>("UserId"),permission), "Your role does not permit this action.");
                return action(repo,actor);
            }));
        }

        private Row RequireActor(SqlRepository repo)
        {
            Row actor = actorId.HasValue && sessionVersion.HasValue ? repo.Session(actorId.Value, sessionVersion.Value) : null;
            if (actor == null || !actor.Get<bool>("IsActive") || !actor.Get<bool>("PersonAvailable"))
            {
                ClearSession();
                throw new SessionExpiredException();
            }
            return actor;
        }

        private static void Log(SqlRepository repo, Row actor, string action, string entity, object key) =>
            repo.Audit(actor.Get<int>("UserId"), actor.Get<string>("Username"), action, entity, Convert.ToString(key,CultureInfo.InvariantCulture));

        private static string StageCode(TestStage stage) => stage.ToString().ToUpperInvariant();
        private static TestStage Stage(string value) => (TestStage)Enum.Parse(typeof(TestStage), value, true);
        private static ApplicationState State(string value) => (ApplicationState)Enum.Parse(typeof(ApplicationState), value, true);
        private static DateTime Local(DateTime utc) => DateTime.SpecifyKind(utc,DateTimeKind.Utc).ToLocalTime();

        public Person Person(int id) => ReadSession((repo, actor) =>
        {
            Require(actor.Get<int>("PersonId") == id || IsAuthorized(repo, actor, OperationalPermissions),
                "Your role does not permit access to this profile.");
            if (peopleById.TryGetValue(id,out var person)) return person;
            person=MapPerson(Found(repo.PersonSummary(id),"The selected person is unavailable. Refresh the screen."));
            peopleById[id]=person;
            return person;
        });
        public Person WithPhoto(Person person)
        {
            if (person == null) return null;
            person.Photo = ReadSession((repo, actor) =>
            {
                Require(actor.Get<int>("PersonId") == person.Id || IsAuthorized(repo, actor, OperationalPermissions),
                    "Your role does not permit access to this profile.");
                return person.HasPhoto ? repo.Photo(person.Id) : null;
            });
            return person;
        }
        public Driver Driver(int id) => Drivers.FirstOrDefault(item=>item.Id==id) ?? throw new BusinessException("The selected driver is unavailable.");
        public LocalLicense License(int id) => Licenses.FirstOrDefault(item=>item.Id==id) ?? throw new BusinessException("The selected license is unavailable.");
        public LicenseApplication Application(int id) => Applications.FirstOrDefault(item=>item.Id==id) ?? throw new BusinessException("The selected application is unavailable.");
        public Person Holder(LocalLicense item) => Person(Driver(item.DriverId).PersonId);
        public LicenseClass Class(string code) => Classes.FirstOrDefault(item=>item.Code==code) ?? throw new BusinessException("The selected class is unavailable.");
        public ServiceType PreviewFee(string code) => ApplicationTypes.Single(item=>item.Code==code);
        public string Money(decimal amount,string code) =>
            $"{code} {amount.ToString("N"+(currencies.TryGetValue(code ?? "",out int digits)?digits:3),CultureInfo.CurrentCulture)}";
        public IReadOnlyDictionary<string, int> Reports() => ReadAllowed(ViewAudit, () => reportCounts);
        public int ReportCount(string key) => Reports().TryGetValue(key,out int count)?count:0;
        public IReadOnlyList<StatusEvent> ApplicationHistory(int id) => ReadSession((repo, actor) =>
        {
            int user=actor.Get<int>("UserId");
            Require(repo.HasPermission(user,ProcessApplications)||repo.HasPermission(user,RecordTests)||repo.HasPermission(user,IssueLicenses),
                "Your role does not permit access to application history.");
            return repo.StatusHistory(id).Select(r=>new StatusEvent(State(r.Get<string>("StatusCode")),Local(r.Get<DateTime>("ChangedAtUtc")),r.Get<string>("Username"))).ToArray();
        });

        private void ValidateMoney(decimal fee, string currency)
        {
            Require(currency != null && currencies.TryGetValue(currency,out _),"Select a configured currency.");
            Require(fee>=0 && fee<=999999999.999m && decimal.Round(fee,currencies[currency])==fee,"Enter a valid amount for the selected currency's decimal precision.");
        }
        internal static void Require(bool condition,string message)
        {
            if (!condition) throw new BusinessException(message);
        }
        private static string Text(string value,int limit,string label,bool required=false)
        {
            string text=value?.Trim();
            Require(!required || !string.IsNullOrWhiteSpace(text),$"Enter {label}.");
            Require(text==null || text.Length<=limit,$"Use at most {limit} characters for {label}.");
            return string.IsNullOrEmpty(text)?null:text;
        }
        private static Row Found(Row row,string message) => row ?? throw new BusinessException(message);
        private static Row AvailablePerson(SqlRepository repo,int id)
        {
            var row=Found(repo.LockPerson(id),"The selected person is unavailable.");
            Require(!row.Get<DateTime?>("ArchivedAtUtc").HasValue,"The selected person is archived.");
            return row;
        }
    }
}
