using System;
using System.Collections.Generic;
using System.Linq;
using DVLD.DataAccess;

namespace DVLD.Business
{
    public sealed partial class WorkspaceService
    {
        public IReadOnlyList<TestStage> RequiredStages(LicenseApplication application) =>
            stages.TryGetValue(application.TypeCode,out var required) ? required : [];

        public IEnumerable<TestAppointment> TestHistory(int application) =>
            Appointments.Where(item=>item.ApplicationId==application).OrderByDescending(item=>item.Id);

        public bool HasPassed(int application,TestStage stage) =>
            Appointments.Any(t=>t.ApplicationId==application && t.Stage==stage && t.Outcome==TestOutcome.Passed);

        public TestStage? NextStage(LicenseApplication application) =>
            application.Status==ApplicationState.Pending
                ? RequiredStages(application).Where(stage=>!HasPassed(application.Id,stage)).Select(stage=>(TestStage?)stage).FirstOrDefault()
                : null;

        public bool CanIssue(LicenseApplication application) =>
            application.TypeCode is FirstTime or Renewal && application.Status==ApplicationState.Pending &&
            (application.TypeCode!=Renewal || application.PredecessorId.HasValue) &&
            RequiredStages(application).Count>0 && NextStage(application)==null;

        public LicenseApplication CreateLocalApplication(int personId,LicenseClass licenseClass,string notes)
        {
            notes=Text(notes,1200,"notes");
            return Write(ProcessApplications,(repo,actor)=>
            {
                var person=AvailablePerson(repo,personId);
                var offer=Found(repo.ClassByCode(licenseClass.Code),"Select a valid license class.");
                Require(offer.Get<bool>("IsActive"),"This license class is inactive.");
                DateTime now=DateTime.UtcNow;
                Require(person.Get<DateTime>("BirthDate").AddYears(offer.Get<int>("MinimumAge"))<=now.Date,
                    "The applicant does not meet the minimum age for this class.");
                int classId=offer.Get<int>("LicenseClassId");
                Require(!repo.HasLocalRoot(personId,classId),"A first-time license already exists for this person and class.");
                int app=repo.InsertApplication(personId,FirstTime,classId,actor.Get<int>("UserId"),now,notes);
                repo.AddLocalSubtype(app);
                Log(repo,actor,"CREATED","APPLICATION",app);
                return new LicenseApplication{Id=app};
            });
        }

        public void CancelApplication(LicenseApplication application) => Write(ProcessApplications,(repo,actor)=>
        {
            Pending(repo,application.Id);
            repo.CloseAppointments(application.Id);
            repo.Transition(application.Id,"CANCELLED",actor.Get<int>("UserId"),DateTime.UtcNow);
            Log(repo,actor,"CANCELLED","APPLICATION",application.Id);
            return true;
        });

        public TestAppointment ScheduleTest(LicenseApplication application,TestStage stage,DateTime scheduled,string notes,int? requiredPrevious=null)
        {
            notes=Text(notes,1200,"appointment notes");
            var when=ToUtc(scheduled);
            return Write(RecordTests,(repo,actor)=>
            {
                Pending(repo,application.Id);
                var next=repo.RequiredTests(application.Id).FirstOrDefault(t=>!t.Get<bool>("Passed"));
                Require(next!=null && next.Get<string>("TestTypeCode")==StageCode(stage),"Pass the earlier required stages before scheduling this test.");
                var prior=repo.LatestAttempt(application.Id,StageCode(stage));
                Require(prior?.Get<string>("AppointmentStatus")!="OPEN","This stage already has an open appointment.");
                int? previous=prior?.Get<int>("AppointmentId");
                Require(!requiredPrevious.HasValue || (previous==requiredPrevious && prior.Get<bool?>("Passed")==false),
                    "Choose the most recent failed attempt for this retake.");
                int attempt=(prior?.Get<int>("AttemptNumber")??0)+1;
                Require(attempt<=short.MaxValue,"This test cannot accept another attempt.");
                DateTime now=DateTime.UtcNow;
                Require(when>=now.AddSeconds(1),"Select a future date and time.");
                int id=repo.InsertAppointment(application.Id,StageCode(stage),attempt,previous,now,when,actor.Get<int>("UserId"),notes);
                Log(repo,actor,attempt==1?"SCHEDULED":"REBOOKED","TEST_APPOINTMENT",id);
                return new TestAppointment{Id=id};
            });
        }

        public void RecordTest(TestAppointment appointment,TestOutcome outcome,string notes,int? score=null,DateTime? takenAt=null)
        {
            notes=Text(notes,1200,"result notes");
            Require(outcome is TestOutcome.Passed or TestOutcome.Failed,"Select a pass or fail result.");
            Require(score==null || score is >=0 and <=100,"Enter a score between 0 and 100.");
            Write(RecordTests,(repo,actor)=>
            {
                var selected=Found(repo.Appointment(appointment.Id),"The selected appointment is unavailable.");
                int app=selected.Get<int>("ApplicationId");
                Pending(repo,app);
                selected=Found(repo.Appointment(appointment.Id),"The selected appointment is unavailable.");
                Require(selected.Get<string>("AppointmentStatus")=="OPEN","Choose an open appointment.");
                var now=DateTime.UtcNow;
                var taken=takenAt.HasValue ? ToUtc(takenAt.Value) : now;
                Require(taken>=selected.Get<DateTime>("ScheduledAtUtc") && taken<=now,"Record the result at or after the scheduled test time.");
                repo.InsertResult(appointment.Id,outcome==TestOutcome.Passed,score,taken,now,actor.Get<int>("UserId"),notes);
                Log(repo,actor,outcome==TestOutcome.Passed?"PASSED":"FAILED","TEST_APPOINTMENT",appointment.Id);
                return true;
            });
        }

        private static DateTime ToUtc(DateTime time)
        {
            if (time.Kind==DateTimeKind.Utc) return time;
            var local=DateTime.SpecifyKind(time,DateTimeKind.Unspecified);
            Require(!TimeZoneInfo.Local.IsInvalidTime(local) && !TimeZoneInfo.Local.IsAmbiguousTime(local),
                "Choose an unambiguous local date and time.");
            return TimeZoneInfo.ConvertTimeToUtc(local,TimeZoneInfo.Local);
        }

        public LocalLicense IssueFirstLicense(LicenseApplication application) => Write(IssueLicenses,(repo,actor)=>
        {
            var person=AvailablePerson(repo,application.PersonId);
            var existing=repo.LockDriver(application.PersonId);
            var pending=Pending(repo,application.Id);
            Require(pending.Get<string>("ApplicationTypeCode")==FirstTime && pending.Get<int>("PersonId")==application.PersonId,
                "Choose a first-time application for this person.");
            AllTestsPassed(repo,application.Id);
            int classId=pending.Get<int>("LicenseClassId");
            var licenseClass=Found(repo.ClassById(classId),"The license class is unavailable.");
            var now=DateTime.UtcNow;
            Require(person.Get<DateTime>("BirthDate").AddYears(licenseClass.Get<int>("MinimumAge"))<=now.Date,
                "The applicant does not meet the minimum age for this class.");
            Require(!repo.HasLocalRoot(application.PersonId,classId),"A first-time license has already been issued for this class.");
            int driver=existing?.Get<int>("DriverId")??repo.InsertDriver(application.PersonId,now);
            int id=repo.InsertLicense(application.Id,driver,classId,null,now,now.Date.AddYears(licenseClass.Get<int>("ValidityYears")),
                licenseClass.Get<decimal>("DefaultIssueFee"),licenseClass.Get<string>("CurrencyCode"));
            Complete(repo,actor,application.Id,now,"ISSUED","LOCAL_LICENSE",id);
            return new LocalLicense{Id=id};
        });

        public static string ServiceCode(LocalService service) => service switch
        {
            LocalService.Renewal=>Renewal, LocalService.LostReplacement=>"LOST_REPLACEMENT",_=>"DAMAGED_REPLACEMENT"
        };

        public LicenseApplication PendingRenewal(LocalLicense license) =>
            Applications.FirstOrDefault(a=>a.PredecessorId==license.Id && a.TypeCode==Renewal && a.Status==ApplicationState.Pending);

        public LicenseApplication StartRenewal(LocalLicense license,string notes)
        {
            notes=Text(notes,1200,"renewal notes");
            return Write(IssueLicenses,(repo,actor)=>
            {
                var source=CurrentLicense(repo,license.Id,DateTime.UtcNow.Date,allowExpired:true);
                int id=repo.InsertApplication(source.Get<int>("PersonId"),Renewal,source.Get<int>("LicenseClassId"),
                    actor.Get<int>("UserId"),DateTime.UtcNow,notes);
                repo.AddRenewalSource(id,license.Id);
                Log(repo,actor,"REQUESTED_RENEWAL","APPLICATION",id);
                return new LicenseApplication{Id=id};
            });
        }

        public LocalLicense CompleteRenewal(LicenseApplication application) => Write(IssueLicenses,(repo,actor)=>
        {
            int oldId=repo.RenewalSource(application.Id)??throw new BusinessException("Start a renewal request for the current license.");
            var now=DateTime.UtcNow;
            var old=CurrentLicense(repo,oldId,now.Date,allowExpired:true);
            var pending=Pending(repo,application.Id);
            Require(pending.Get<string>("ApplicationTypeCode")==Renewal && pending.Get<int>("PersonId")==old.Get<int>("PersonId") &&
                pending.Get<int>("LicenseClassId")==old.Get<int>("LicenseClassId"),"The renewal does not match this license.");
            AllTestsPassed(repo,application.Id);
            var licenseClass=Found(repo.ClassById(old.Get<int>("LicenseClassId")),"The license class is unavailable.");
            DateTime expiry=old.Get<DateTime>("ExpiresOn");
            expiry=(expiry>now.Date?expiry:now.Date).AddYears(licenseClass.Get<int>("ValidityYears"));
            return Successor(repo,actor,old,oldId,application.Id,now,expiry,licenseClass.Get<string>("CurrencyCode"),"RENEWED");
        });

        public LocalLicense ProcessLocalService(LocalLicense license,LocalService service,string notes)
        {
            Require(service is LocalService.LostReplacement or LocalService.DamagedReplacement,"Use the renewal request and vision test workflow.");
            notes=Text(notes,1200,"replacement notes");
            return Write(IssueLicenses,(repo,actor)=>
            {
                var now=DateTime.UtcNow;
                var old=CurrentLicense(repo,license.Id,now.Date);
                Require(!repo.HasPendingRenewal(license.Id),
                    "Complete or cancel the pending renewal before replacing this license.");
                string code=ServiceCode(service);
                int app=repo.InsertApplication(old.Get<int>("PersonId"),code,old.Get<int>("LicenseClassId"),actor.Get<int>("UserId"),now,notes);
                string currency=Found(repo.ClassById(old.Get<int>("LicenseClassId")),"The class is unavailable.").Get<string>("CurrencyCode");
                return Successor(repo,actor,old,license.Id,app,now,old.Get<DateTime>("ExpiresOn"),currency,"REPLACED");
            });
        }

        private static LocalLicense Successor(SqlRepository repo,Row actor,Row old,int oldId,int app,DateTime now,DateTime expires,string currency,string action)
        {
            repo.Supersede(oldId,now);
            int id=repo.InsertLicense(app,old.Get<int>("DriverId"),old.Get<int>("LicenseClassId"),oldId,now,expires,0m,currency);
            Complete(repo,actor,app,now,action,"LOCAL_LICENSE",id);
            return new LocalLicense{Id=id};
        }

        public InternationalLicense IssueInternational(LocalLicense license,string notes,bool replaceActive=false)
        {
            notes=Text(notes,1200,"application notes");
            return Write(IssueLicenses,(repo,actor)=>
            {
                var now=DateTime.UtcNow;
                var local=CurrentLicense(repo,license.Id,now.Date);
                Require(local.Get<string>("ClassCode")=="ORDINARY_CAR","An active ordinary car license is required.");
                int person=local.Get<int>("PersonId");
                var driver=Found(repo.LockDriver(person),"The driver is unavailable.");
                var prior=repo.LastInternational(driver.Get<int>("DriverId"));
                int? previous=prior?.Get<int>("InternationalLicenseId");
                bool active=prior!=null && !prior.Get<DateTime?>("ReplacedAtUtc").HasValue && prior.Get<DateTime>("ExpiresOn")>=now.Date;
                Require(!active||replaceActive,"Confirm replacement of the current international license.");
                Require(!replaceActive||active,"There is no active international license to replace.");
                var settings=repo.Settings();
                DateTime limit=now.Date.AddYears(settings.Get<int>("InternationalValidityYears"));
                DateTime localLimit=local.Get<DateTime>("ExpiresOn");
                int app=repo.InsertApplication(person,International,local.Get<int>("LicenseClassId"),actor.Get<int>("UserId"),now,notes);
                if (active) repo.ReplaceInternational(previous.Value,now);
                int id=repo.InsertInternational(app,license.Id,previous,now,limit<localLimit?limit:localLimit);
                Complete(repo,actor,app,now,active?"REPLACED":"ISSUED","INTERNATIONAL_LICENSE",id);
                return new InternationalLicense{Id=id};
            });
        }

        public void Detain(LocalLicense license,string reason,decimal fine,string currency=null)
        {
            reason=Text(reason,500,"a detention reason",true);
            currency ??= Settings?.Currency;
            ValidateMoney(fine,currency);
            Write(IssueLicenses,(repo,actor)=>
            {
                DateTime now=DateTime.UtcNow;
                CurrentLicense(repo,license.Id,now.Date);
                int id=repo.InsertDetention(license.Id,actor.Get<int>("UserId"),now,reason,fine,currency);
                Log(repo,actor,"DETAINED","DETENTION",id);
                return true;
            });
        }

        public void Release(Detention record,string notes)
        {
            notes=Text(notes,1200,"release notes");
            Write(IssueLicenses,(repo,actor)=>
            {
                var old=Found(repo.LockLicense(record.LicenseId),"The local license is unavailable.");
                Require(!old.Get<DateTime?>("SupersededAtUtc").HasValue,"This license has been superseded.");
                var detention=Found(repo.LockDetention(record.Id),"The detention is unavailable.");
                Require(detention.Get<int>("LicenseId")==record.LicenseId && !detention.Get<DateTime?>("ReleasedAtUtc").HasValue,
                    "This detention has already been released or does not match the license.");
                var now=DateTime.UtcNow;
                int app=repo.InsertApplication(old.Get<int>("PersonId"),ReleaseService,old.Get<int>("LicenseClassId"),
                    actor.Get<int>("UserId"),now,notes);
                repo.Release(record.Id,app,actor.Get<int>("UserId"),now);
                Complete(repo,actor,app,now,"RELEASED","DETENTION",record.Id);
                return true;
            });
        }

        private static Row Pending(SqlRepository repo,int id)
        {
            var app=Found(repo.LockApplication(id),"The application is unavailable.");
            Require(app.Get<string>("StatusCode")=="PENDING","The application is no longer pending.");
            return app;
        }

        private static Row CurrentLicense(SqlRepository repo,int id,DateTime on,bool allowExpired=false)
        {
            var row=Found(repo.LockLicense(id),"The local license is unavailable.");
            Require(!row.Get<DateTime?>("SupersededAtUtc").HasValue && !row.Get<bool>("Detained"),"Choose a current, non-detained local license.");
            Require(row.Get<DateTime>("IssuedOn")<=on && (allowExpired || row.Get<DateTime>("ExpiresOn")>=on),"Choose a valid local license.");
            return row;
        }

        private static void AllTestsPassed(SqlRepository repo,int app)
        {
            var requirements=repo.RequiredTests(app);
            Require(requirements.Count>0 && requirements.All(t=>t.Get<bool>("Passed")),"Pass every required test before issuing the license.");
        }

        private static void Complete(SqlRepository repo,Row actor,int app,DateTime now,string action,string entity,int key)
        {
            repo.Transition(app,"COMPLETED",actor.Get<int>("UserId"),now);
            Log(repo,actor,action,entity,key);
        }

        public void SaveFees(bool tests,IEnumerable<ServiceType> offers) => Write(ManageSettings,(repo,actor)=>
        {
            foreach (var offer in offers)
            {
                ValidateMoney(offer.Fee,offer.Currency);
                if (tests) repo.SaveTestType(offer.Code,offer.Fee,offer.Currency);
                else repo.SaveApplicationType(offer.Code,offer.Fee,offer.Currency,offer.Active);
                Log(repo,actor,"FEE_CONFIGURED",tests?"TEST_TYPE":"APPLICATION_TYPE",offer.Code);
            }
            return true;
        });

        public void SaveLicenseClass(LicenseClass entry,string name,int age,int years,decimal fee,string currency,bool active)
        {
            name=Text(name,100,"a class name",true);
            Require(age is >=16 and <=100 && years is >=1 and <=25,"Check the minimum age and validity period.");
            ValidateMoney(fee,currency);
            Write(ManageSettings,(repo,actor)=>
            {
                Found(repo.ClassByCode(entry.Code),"The license class is unavailable.");
                repo.SaveClass(entry.Code,name,age,years,fee,currency,active);
                Log(repo,actor,"UPDATED","LICENSE_CLASS",entry.Code);
                return true;
            });
        }

        public void SaveSettings(int activity,bool feedback,string office,int validity,string currency)
        {
            office=Text(office,100,"an office name",true);
            Require(activity is >=3 and <=25 && validity is >=1 and <=5,"Check the activity limit and international validity.");
            ValidateMoney(0,currency);
            Write(ManageSettings,(repo,actor)=>
            {
                repo.SaveSettings(activity,feedback,office,validity,currency);
                Log(repo,actor,"UPDATED","SETTINGS",1);
                return true;
            });
        }
    }
}
