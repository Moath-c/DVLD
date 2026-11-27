using System;
using System.Collections.Generic;
using System.Linq;
using DVLD.DataAccess;

namespace DVLD.Business
{
    public sealed partial class WorkspaceService
    {
        public RecordPage<Person> BrowsePeople(PageRequest request) => ReadPage(ManagePeople,request,
            (repo,offset)=>repo.BrowsePeople(request.Term,request.Filter,offset,request.Size,request.Sort,request.Descending),MapPerson);
        public RecordPage<Activity> BrowseAudit(PageRequest request) => ReadPage(ViewAudit,request,
            (repo,offset)=>repo.BrowseAudit(request.Term,request.Filter,offset,request.Size,request.Sort,request.Descending),MapActivity);
        public RecordPage<LicenseApplication> BrowseApplications(PageRequest request) => ReadPage(ProcessApplications,request,
            (repo,offset)=>repo.BrowseApplications(request.Term,request.Filter,offset,request.Size,request.Sort,request.Descending),MapApplication);
        public RecordPage<TestAppointment> BrowseAppointments(PageRequest request) => ReadPage(RecordTests,request,
            (repo,offset)=>repo.BrowseAppointments(request.Term,request.Filter=="Closed"?"Cancelled":request.Filter,
                offset,request.Size,request.Sort,request.Descending),MapAppointment);

        private RecordPage<T> ReadPage<T>(string permission,PageRequest request,Func<SqlRepository,int,List<Row>> query,Func<Row,T> map)
        {
            Require(request!=null && request.Term.Length<=160 && (request.Filter?.Length??0)<=48 &&
                request.Size is >=1 and <=100 && request.Number is >=1 and <=1000000,"Choose a valid page and search term.");
            return ReadSession((repo,actor)=>
            {
                Require(repo.HasPermission(actor.Get<int>("UserId"),permission),"Your role does not permit access to these records.");
                var rows=query(repo,(request.Number-1)*request.Size);
                return new RecordPage<T>(rows.Select(map).ToArray(),rows.Count==0?0:rows[0].Get<long>("ResultCount"));
            });
        }

        public IReadOnlyList<string> AuditAreas() => ReadSession((repo,actor)=>
        {
            Require(repo.HasPermission(actor.Get<int>("UserId"),ViewAudit),"Your role does not permit access to audit history.");
            return repo.AuditAreas().Select(r=>r.Get<string>("EntityType")).ToArray();
        });

        private static Activity MapActivity(Row r) => new Activity(Local(r.Get<DateTime>("OccurredAtUtc")),
            r.Get<string>("ActorName"),r.Get<string>("EntityType"), r.Get<string>("Details") ?? r.Get<string>("ActionCode"),r.Get<string>("EntityKey"));

        public DashboardSnapshot GetDashboard() => ReadSession((repo,actor)=>
        {
            int user=actor.Get<int>("UserId");
            bool reports=repo.HasPermission(user,ViewAudit);
            bool tests=repo.HasPermission(user,RecordTests);
            DateTime now=DateTime.UtcNow;
            var dash=repo.Dashboard();
            int[] counts=new[]{"TotalPeople","TotalDrivers","ActiveLocalLicenses","PendingApplications","UpcomingTests","DetainedLicenses"}.Select(dash.Get<int>).ToArray();
            var next= tests ? repo.UpcomingAppointments(now).Select(r=>new AppointmentPreview(r.Get<int>("AppointmentId"),r.Get<int>("ApplicationId"),
                r.Get<string>("FullName"),Stage(r.Get<string>("TestTypeCode")).ToString(),Local(r.Get<DateTime>("ScheduledAtUtc")))).ToArray() : [];
            if (!reports) return new DashboardSnapshot(counts,[],[],[],next,[],false,tests);
            var states=repo.ApplicationStatistics().GroupBy(r=>r.Get<string>("StatusCode")).ToDictionary(g=>g.Key,g=>g.Sum(r=>r.Get<int>("Total")));
            var results=repo.TestStatistics().GroupBy(r=>r.Get<string>("DisplayStatus")).ToDictionary(g=>g.Key,g=>g.Sum(r=>r.Get<int>("Total")));
            var first=new DateTime(now.Year,now.Month,1).AddMonths(-5);
            var months=repo.IssuanceMonths(first,now.Date.AddDays(1));
            int MonthTotal(DateTime month,string kind) => months.Where(r=>r.Get<DateTime>("MonthStart")==month&&r.Get<string>("Kind")==kind)
                .Sum(r=>r.Get<int>("Total"));
            var issuance=Enumerable.Range(0,6).Select(i=>first.AddMonths(i))
                .Select(month=>new IssuanceMonth(month,MonthTotal(month,"Local"),MonthTotal(month,"International"))).ToArray();
            var recent=repo.RecentAudit(Settings.RecentActivityLimit).Select(MapActivity).ToArray();
            return new DashboardSnapshot(counts,
                new[]{"PENDING","COMPLETED","CANCELLED"}.Select(key=>states.TryGetValue(key,out int n)?n:0).ToArray(),
                new[]{"Passed","Failed"}.Select(key=>results.TryGetValue(key,out int n)?n:0).ToArray(),issuance,next,recent,true,tests);
        });

        public ReportDocument BuildReport(string kind,int days) => ReadSession((repo,actor)=>
        {
            Require(repo.HasPermission(actor.Get<int>("UserId"),ViewAudit),"Your role does not permit reporting or export.");
            Require(kind is "Applications" or "License issuance" or "Test outcomes","Choose a supported report.");
            Require(days is 0 or 30 or 90 or 365,"Choose a supported UTC reporting period.");
            DateTime now=DateTime.UtcNow;
            DateTime start=days==0?new DateTime(1900,1,1):now.Date.AddDays(1-days);
            var rows=repo.Report(kind,start,now.Date.AddDays(1)).Select(r=>new ReportLine(r.Get<string>("Category"),
                ReportOutcome(r.Get<string>("Outcome")),r.Get<string>("CurrencyCode"),r.Get<long>("Quantity"),r.Get<decimal>("Fees"))).ToArray();
            string period=days==0?$"All dates through {now:yyyy-MM-dd} UTC":$"{start:yyyy-MM-dd} to {now:yyyy-MM-dd} UTC";
            return new ReportDocument(kind,period,now,rows);
        });

        private static string ReportOutcome(string code) => code switch
        {
            "PENDING" => "Pending",
            "COMPLETED" => "Completed",
            "CANCELLED" => "Cancelled",
            "FIRST_LOCAL" => "First-time",
            "RENEWAL" => "Renewal",
            "LOST_REPLACEMENT" => "Lost replacement",
            "DAMAGED_REPLACEMENT" => "Damaged replacement",
            "INTERNATIONAL" => "International",
            _ => code
        };
    }
}
