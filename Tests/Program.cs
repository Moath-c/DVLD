using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DVLD.Business;
using DVLD.DataAccess;

namespace DVLD.Tests
{
    internal static partial class Program
    {
        private static int checks;
        private static string connection;
        private static string username;
        private static string password;

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length<1)
                    throw new InvalidOperationException("Use Tests/Run.ps1 to create the isolated test database.");
                bool restart=args[0]=="--verify-restart";
                var settings=new SqlConnectionStringBuilder(restart ? Environment.GetEnvironmentVariable("DVLD_CONNECTION_STRING") : args[0]);
                if (!Regex.IsMatch(settings.InitialCatalog,@"^DVLD_Portfolio_Phase4Test_[0-9a-f]{12}$"))
                    throw new InvalidOperationException("Tests only run against the isolated Phase 4 databases.");
                connection=settings.ConnectionString;
                if (restart)
                {
                    VerifyRestart(args[1],Console.ReadLine(),Console.ReadLine(),Console.ReadLine(),Console.ReadLine());
                    return 0;
                }
                UnitTests();
                IntegrationTests();
                if (args.Length>1) VerifyUi(args[1]);
                Console.WriteLine($"{checks} checks passed.");
                return 0;
            }
            catch (Exception failure)
            {
                Console.Error.WriteLine(failure);
                return 1;
            }
        }

        private static void Check(bool condition,string title)
        {
            if (!condition) throw new InvalidOperationException("FAIL "+title);
            checks++;
            Console.WriteLine("PASS "+title);
        }

        private static void Reject(Action action,string title)
        {
            try { action(); }
            catch (BusinessException) { Check(true,title); return; }
            throw new InvalidOperationException("FAIL "+title);
        }

        private static string NewPassword() => Guid.NewGuid().ToString("N");

        private static WorkspaceService RuntimeService() => new WorkspaceService(new SqlDatabase(connection, sql =>
        {
            using var command = new SqlCommand("EXECUTE AS USER='dvld_quality_runtime';", sql);
            command.ExecuteNonQuery();
        }));

        private static void UnitTests()
        {
            string sample=NewPassword();
            var first=Passwords.Create(sample);
            var second=Passwords.Create(sample);
            Check(!first.Salt.SequenceEqual(second.Salt) && !first.Hash.SequenceEqual(second.Hash),"Password hashing uses independent salts");
            Check(Passwords.Verify(sample,first.Hash,first.Salt,Passwords.Algorithm,first.Parameters),"PBKDF2 verifies the correct password");
            Check(!Passwords.Verify(NewPassword(),first.Hash,first.Salt,Passwords.Algorithm,first.Parameters),"PBKDF2 rejects a different password");
            Check(!Passwords.Verify(sample,first.Hash,first.Salt,"UNKNOWN",first.Parameters) &&
                !Passwords.Verify(sample,first.Hash,first.Salt,Passwords.Algorithm,"{\"iterations\":2147483647}"),"Credential metadata fails closed");
            Reject(()=>Passwords.Create("short"),"Password policy rejects weak length");
            Reject(()=>new WorkspaceService("Data Source=.;Initial Catalog=master;User ID=invalid"),"Connection configuration requires Windows authentication");
        }

        private static Person Person(string key,string name) => new Person
        {
            NationalNumber=key,Name=name,BirthDate=new DateTime(1987,6,1),Country="JO",Email=key.ToLowerInvariant()+"@example.test"
        };

        private static void IntegrationTests()
        {
            var admin=new WorkspaceService(connection);
            username="qa.admin";
            password=NewPassword();
            admin.ProvisionAdministrator(Person("QA-ADMIN","QA Administrator"),username,password);
            Reject(()=>admin.ProvisionAdministrator(Person("QA-OTHER-ADMIN","Other Administrator"),"qa.other",NewPassword()),"Initial provisioning runs only once");
            ExecuteSql("""
                CREATE USER dvld_quality_runtime WITHOUT LOGIN;
                ALTER ROLE dvld_runtime ADD MEMBER dvld_quality_runtime;
                """);
            admin = RuntimeService();
            Reject(()=>admin.ProvisioningCountries(),"Unprivileged runtime cannot use administrator provisioning");
            Reject(()=>admin.SignIn(username,NewPassword()),"Invalid password is rejected and leaves no signed-in account");
            Check(admin.CurrentUser==null,"Failed sign-in leaves no authenticated state");
            admin.SignIn(username,password);
            Check(admin.Can(WorkspaceService.ManageAccounts) && admin.Can(WorkspaceService.ViewAudit),"Administrator receives configured permissions");
            Check(admin.Classes.Count==7 && admin.DashboardCounts[0]==1,"Seven classes and dashboard values are read from SQL");
            Check(admin.Countries.Count==249 && admin.Countries.Single(country=>country.Code=="JO").Name=="Jordan"
                && admin.Countries.Any(country=>country.Code=="NP"),"ISO catalog includes 249 codes and preserves Jordan's code and label");

            var applicant=Person("QA-APPLICANT","QA Applicant");
            admin.SavePerson(applicant);
            Reject(()=>admin.SavePerson(Person("qa-applicant","Duplicate")),"Case-insensitive duplicate national number is rejected");
            applicant.Phone="555-0110";
            admin.SavePerson(applicant);
            var temporary=Person("QA-REMOVE","QA Temporary");
            admin.SavePerson(temporary);
            admin.DeletePerson(temporary);
            admin.Reload();
            Check(admin.Person(applicant.Id).Phone=="555-0110" && admin.People.All(item=>item.Id!=temporary.Id),"People create, update, retrieve, and safe delete");
            var birth=Person("QA-YOUNG","Under minimum age");
            birth.BirthDate=DateTime.UtcNow.Date.AddYears(-16);
            admin.SavePerson(birth);
            var car=admin.Class("ORDINARY_CAR");
            Reject(()=>admin.CreateLocalApplication(birth.Id,car,null),"Minimum age is enforced at application creation");

            var employee=Person("QA-EXAMINER","QA Examiner");
            admin.SavePerson(employee);
            string examinerPassword=NewPassword();
            var examiner=new UserAccount{PersonId=employee.Id,Username="qa.examiner",RoleCodes=["EXAMINER"]};
            admin.SaveUser(examiner,examinerPassword);
            var employeeSession=RuntimeService();
            employeeSession.SignIn(examiner.Username,examinerPassword);
            Check(employeeSession.Can(WorkspaceService.RecordTests) && !employeeSession.Can(WorkspaceService.ViewAudit) && employeeSession.Activity.Count==0 &&
                employeeSession.Users.Count==0,"Examiner reads authorized modules without audit or user list");
            Reject(()=>employeeSession.SavePerson(Person("QA-DENIED","Denied Person")),"Permission is enforced when calling the Business Layer directly");
            Reject(()=>employeeSession.BuildReport("Applications",30),"Report export dataset requires audit authorization");
            Reject(()=>employeeSession.BrowsePeople(new PageRequest("",1,10)),"People paging cannot bypass authorization");
            var examinerRole=admin.Roles.Single(role=>role.Code=="EXAMINER");
            admin.SavePermissions(examinerRole, []);
            Reject(()=>_ = employeeSession.Appointments.Count,"Revoked permissions deny access to cached test records");
            Reject(()=>_ = employeeSession.Person(applicant.Id),"Revoked permissions deny cached personal data");
            Check(employeeSession.AuthorizationChanged(),"Role changes are detected in an existing session");
            admin.SavePermissions(examinerRole, examinerRole.Permissions);
            var deactivationSession=RuntimeService();
            deactivationSession.SignIn(examiner.Username,examinerPassword);
            admin.SetAccountActive(examiner,false);
            Reject(()=>employeeSession.Reload(),"Deactivation invalidates workflow access in an existing session");
            Reject(()=>employeeSession.SignIn(examiner.Username,examinerPassword),"Inactive user cannot authenticate");
            admin.SetAccountActive(examiner,true);
            Reject(()=>deactivationSession.Reload(),"Reactivation does not restore an older session");
            string newExaminer=NewPassword();
            var resetSession=RuntimeService();
            resetSession.SignIn(examiner.Username,examinerPassword);
            admin.ResetPassword(examiner,newExaminer);
            Reject(()=>resetSession.Reload(),"Administrator reset invalidates another live session");
            Reject(()=>employeeSession.SignIn(examiner.Username,examinerPassword),"Password reset invalidates old credentials");
            employeeSession.SignIn(examiner.Username,newExaminer);
            employeeSession.SignOut();
            Check(employeeSession.CurrentUser==null && !employeeSession.Can(WorkspaceService.RecordTests),"Logout clears account and capabilities");
            Reject(()=>admin.SaveUser(new UserAccount{Id=admin.CurrentUser.Id,PersonId=admin.CurrentUser.PersonId,Username="qa.must.rollback",
                RoleCodes=["EXAMINER"]}),"Last administrator role cannot be removed");
            admin.Reload();
            Check(admin.CurrentUser.Username==username && admin.CurrentUser.RoleCodes.Contains("ADMINISTRATOR"),"Failed last-admin edit rolled back username and role changes");

            var issuedApplication=admin.CreateLocalApplication(applicant.Id,car,"First issue integration");
            admin.Reload();
            var application=admin.Application(issuedApplication.Id);
            Reject(()=>admin.CreateLocalApplication(applicant.Id,car,null),"Duplicate pending application rejected");
            Reject(()=>admin.DeletePerson(applicant),"Linked applicant cannot be hard-deleted");
            Reject(()=>admin.ScheduleTest(application,TestStage.Written,DateTime.UtcNow.AddMinutes(2),null),"Written appointment cannot precede vision");
            Reject(()=>admin.IssueFirstLicense(application),"First issue blocked before required tests");
            var firstVision=Book(admin,application,TestStage.Vision);
            Reject(()=>admin.ScheduleTest(application,TestStage.Vision,DateTime.UtcNow.AddMinutes(3),null),"Duplicate open appointment rejected");
            Reject(()=>admin.RecordTest(firstVision,TestOutcome.Failed,null,30,DateTime.UtcNow.AddMinutes(-5)),"Early test result is rejected");
            Finish(admin,firstVision,TestOutcome.Failed,40);
            var secondVision=Book(admin,application,TestStage.Vision,firstVision.Id);
            Finish(admin,secondVision,TestOutcome.Passed,80);
            Finish(admin,Book(admin,application,TestStage.Written),TestOutcome.Passed,90);
            Finish(admin,Book(admin,application,TestStage.Practical),TestOutcome.Passed,85);
            admin.Reload();
            Check(admin.TestHistory(application.Id).Count()==4 &&
                admin.TestHistory(application.Id).Single(item=>item.Id==secondVision.Id).PreviousAppointmentId==firstVision.Id &&
                admin.TestHistory(application.Id).Single(item=>item.Id==secondVision.Id).Score==80,"Passed retake keeps the prior failure and optional score");
            var first=admin.IssueFirstLicense(application);
            admin.Reload();
            Check(admin.Application(application.Id).Status==ApplicationState.Completed && admin.ApplicationHistory(application.Id).Count==2
                && admin.Drivers.Count(d=>d.PersonId==applicant.Id)==1,"First local issue completes history and creates exactly one driver");

            var start=admin.StartRenewal(admin.License(first.Id),"Renewal integration");
            admin.Reload();
            var renewal=admin.Application(start.Id);
            Reject(()=>admin.CompleteRenewal(renewal),"Renewal cannot complete without a vision pass");
            Reject(()=>admin.ProcessLocalService(admin.License(first.Id),LocalService.LostReplacement,null),
                "Replacement cannot strand a pending renewal");
            Finish(admin,Book(admin,renewal,TestStage.Vision),TestOutcome.Passed,100);
            var renewed=admin.CompleteRenewal(renewal);
            admin.Reload();
            Check(admin.License(renewed.Id).PreviousLicenseId==first.Id && admin.License(first.Id).Status=="Superseded",
                "Vision-verified renewal supersedes and links its predecessor");
            var lost=admin.ProcessLocalService(admin.License(renewed.Id),LocalService.LostReplacement,"Lost");
            admin.Reload();
            var damaged=admin.ProcessLocalService(admin.License(lost.Id),LocalService.DamagedReplacement,"Damaged");
            admin.Reload();
            var current=admin.License(damaged.Id);
            Check(current.PreviousLicenseId==lost.Id && admin.License(lost.Id).PreviousLicenseId==renewed.Id
                && current.Expires==admin.License(renewed.Id).Expires,"Lost and damaged replacements preserve the predecessor chain and expiration");

            var foreign=admin.IssueInternational(current,"First international");
            Reject(()=>admin.IssueInternational(current,null),"An active international license requires explicit replacement");
            var foreignReplaced=admin.IssueInternational(current,"Replacement",true);
            admin.Reload();
            Check(admin.InternationalLicenses.Single(item=>item.Id==foreign.Id).Status=="Superseded" &&
                admin.InternationalLicenses.Single(item=>item.Id==foreignReplaced.Id).PreviousId==foreign.Id,
                "International replacement atomically supersedes and links the active issue");
            Reject(()=>admin.IssueInternational(admin.License(first.Id),null),"Superseded local licenses are ineligible for international issuance");

            admin.Detain(current,"QA detention",15.125m,"JOD");
            Reject(()=>admin.Detain(current,"Duplicate hold",5,"USD"),"Duplicate detention is rejected");
            Reject(()=>admin.IssueInternational(current,null,true),"Detained license is ineligible for international replacement");
            Reject(()=>admin.ProcessLocalService(current,LocalService.LostReplacement,null),"Detained license cannot be replaced");
            admin.Reload();
            var hold=admin.Detentions.Single(item=>item.LicenseId==current.Id);
            Check(hold.Fine==15.125m && hold.Currency=="JOD" && admin.License(current.Id).Status=="Detained","Detention preserves three-decimal fine, currency, and state");
            admin.Release(hold,"Release integration");
            admin.Reload();
            Check(admin.Detentions.Single(item=>item.Id==hold.Id).ReleaseApplicationId.HasValue && admin.License(current.Id).Status=="Active",
                "Release completes its application and preserves detention history");

            var cancel=admin.CreateLocalApplication(applicant.Id,admin.Class("SMALL_MOTORCYCLE"),"Cancel test");
            var scheduled=admin.ScheduleTest(cancel,TestStage.Vision,DateTime.UtcNow.AddMinutes(10),null);
            admin.CancelApplication(cancel);
            admin.Reload();
            Check(admin.Application(cancel.Id).Status==ApplicationState.Cancelled &&
                admin.Appointments.Single(item=>item.Id==scheduled.Id).Outcome==TestOutcome.Closed &&
                admin.ApplicationHistory(cancel.Id).Count==2,"Cancellation closes appointments and preserves status history");

            AuditRollback(admin,current);
            VerifyConcurrency(admin,applicant.Id);
            VerifyRuntimeGrants();
            VerifyThrottling(examiner.Username,newExaminer);
            admin.Reload();
            admin.SaveSettings(9,false,"QA Standalone Office",1,"USD");
            string previousPassword=password;
            var anotherAdmin=RuntimeService();
            anotherAdmin.SignIn(username,password);
            password=NewPassword()+NewPassword()+NewPassword();
            admin.ChangeOwnPassword(previousPassword,password);
            Check(admin.CurrentUser==null,"Changing your own password ends the initiating session");
            Reject(()=>_ = anotherAdmin.Activity.Count,"Password change invalidates audit access from other sessions");
            admin.SignOut();

            var restarted=RuntimeService();
            restarted.SignIn(username,password);
            Check(restarted.People.Any(item=>item.Id==applicant.Id) && restarted.License(current.Id).Status=="Active"
                && restarted.Settings.OfficeName=="QA Standalone Office","A new authenticated service reads persistent people, licenses, and settings");
            Check(restarted.DashboardCounts[1]==1 && restarted.DashboardCounts[2]==1 && restarted.DashboardCounts[5]==0
                && restarted.ReportCount("Test.Passed")==4,"Dashboard and reports use real SQL aggregates");
            Check(restarted.Activity.Any(item=>item.Area=="DETENTION" && item.Description=="RELEASED" && item.Actor==username),
                "Audit history captures the authenticated actor, action, and entity");
            VerifyPortfolio(restarted);
            restarted.SignOut();

            var unreachable=new WorkspaceService("Data Source=tcp:127.0.0.1,1;Initial Catalog=Unavailable;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=1");
            Reject(()=>unreachable.SignIn(username,password),"Unreachable database surfaces a controlled error");
            Check(unreachable.CurrentUser==null && unreachable.People.Count==0,"Connectivity failure does not fall back to demo data");
        }

        private static void VerifyThrottling(string account,string secret)
        {
            var limiter=new SqlDatabase(connection);
            for (int i=0;i<5;i++)
                limiter.Read(repo=>repo.BeginSignIn(account));
            Reject(()=>RuntimeService().SignIn(account,secret),"Five reservations block a correct password in the same throttle window");
            ExecuteSql("UPDATE dvld.SignInWindows SET WindowStartedAtUtc=DATEADD(second,-61,SYSUTCDATETIME()) WHERE ScopeType=2;");
            var resumed=RuntimeService();
            resumed.SignIn(account,secret);
            Check(resumed.CurrentUser.Username==account,"Authentication resumes after the throttle window");
            resumed.SignOut();
        }

        private static TestAppointment Book(WorkspaceService service,LicenseApplication application,TestStage stage,int? previous=null) =>
            service.ScheduleTest(application,stage,DateTime.UtcNow.AddSeconds(2),null,previous);

        private static void Finish(WorkspaceService service,TestAppointment test,TestOutcome outcome,int score)
        {
            Thread.Sleep(2200);
            service.RecordTest(test,outcome,null,score);
        }

        private static void ExecuteSql(string sql)
        {
            using var db=new SqlConnection(connection);
            db.Open();
            using var command=new SqlCommand(sql,db);
            command.ExecuteNonQuery();
        }

        private static void AuditRollback(WorkspaceService service,LocalLicense current)
        {
            ExecuteSql("""
                CREATE TRIGGER dvld.TR_Phase3Test_AuditFailure ON dvld.AuditLogs AFTER INSERT AS
                    THROW 51112, 'Intentional isolated rollback test.', 1;
                """);
            try { Reject(()=>service.ProcessLocalService(current,LocalService.LostReplacement,null),"Injected audit error aborts a replacement transaction"); }
            finally { ExecuteSql("DROP TRIGGER dvld.TR_Phase3Test_AuditFailure;"); }
            service.Reload();
            Check(service.License(current.Id).Status=="Active" && !service.Licenses.Any(item=>item.PreviousLicenseId==current.Id),
                "Rollback preserves the current license and prevents a partial replacement");
        }

        private static void VerifyConcurrency(WorkspaceService first,int applicant)
        {
            var second=RuntimeService();
            second.SignIn(username,password);
            var firstClass=first.Class("SMALL_MEDIUM_BUS");
            var secondClass=second.Class("SMALL_MEDIUM_BUS");
            using var gate=new Barrier(2);
            Task<bool> Attempt(WorkspaceService service,LicenseClass item) => Task.Run(()=>
            {
                gate.SignalAndWait();
                try { service.CreateLocalApplication(applicant,item,"Concurrent application"); return true; }
                catch (BusinessException) { return false; }
            });
            var tasks=new[]{Attempt(first,firstClass),Attempt(second,secondClass)};
            Task.WaitAll(tasks);
            first.Reload();
            Check(tasks.Count(task=>task.Result)==1 &&
                first.Applications.Count(item=>item.ClassCode=="SMALL_MEDIUM_BUS" && item.Status==ApplicationState.Pending)==1,
                "Concurrent bookings of the same application produce exactly one pending record");
            second.SignOut();
        }

        private static void VerifyRuntimeGrants()
        {
            ExecuteSql("""
                BEGIN TRANSACTION;
                CREATE USER dvld_test_runtime WITHOUT LOGIN;
                ALTER ROLE dvld_runtime ADD MEMBER dvld_test_runtime;
                EXECUTE AS USER='dvld_test_runtime';
                BEGIN TRY
                    IF IS_ROLEMEMBER('db_owner')=1 OR COALESCE(HAS_PERMS_BY_NAME('dvld.UserCredentials','OBJECT','SELECT'),0)=1
                        OR COALESCE(HAS_PERMS_BY_NAME('dvld.AuditLogs','OBJECT','DELETE'),0)=1
                        OR COALESCE(HAS_PERMS_BY_NAME('dvld','SCHEMA','ALTER'),0)=1
                        OR COALESCE(HAS_PERMS_BY_NAME('dvld.ReadCredential','OBJECT','EXECUTE'),0)=1
                        OR COALESCE(HAS_PERMS_BY_NAME('dvld.SignInWindows','OBJECT','UPDATE'),0)=1
                        THROW 51900,'Runtime principal has excessive permissions.',1;
                    SELECT TotalPeople FROM reporting.vw_Dashboard;
                    EXEC dvld.BeginSignIn @Username=NULL;
                    INSERT dvld.People(NationalNumber,FullName,BirthDate) VALUES(N'QA-RUNTIME',N'Runtime privilege check','19900101');
                    UPDATE dvld.People SET Phone=N'555-0100' WHERE NationalNumber=N'QA-RUNTIME';
                    DELETE FROM dvld.People WHERE NationalNumber=N'QA-RUNTIME';
                    REVERT;
                    ROLLBACK;
                END TRY
                BEGIN CATCH
                    REVERT;
                    IF XACT_STATE()<>0 ROLLBACK;
                    THROW;
                END CATCH
                """);
            Check(true,"SQL runtime role can use necessary operations without administrator, DDL, raw credential reads, or audit deletion");
        }
    }
}
