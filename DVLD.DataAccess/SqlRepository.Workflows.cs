using System;
using System.Collections.Generic;

namespace DVLD.DataAccess
{
    public sealed partial class SqlRepository
    {
        public Row LockPerson(int id) => One("SELECT PersonId,BirthDate,ArchivedAtUtc FROM dvld.People WITH(UPDLOCK,HOLDLOCK) WHERE PersonId=@id", Id("id",id));
        public Row LockApplication(int id) => One("""
            SELECT ApplicationId,PersonId,ApplicationTypeCode,LicenseClassId,StatusCode
            FROM dvld.Applications WITH(UPDLOCK,HOLDLOCK) WHERE ApplicationId=@id
            """, Id("id",id));
        public Row LockLicense(int id) => One("""
            SELECT l.LicenseId,d.PersonId,l.DriverId,l.LicenseClassId,c.ClassCode,l.ExpiresOn,l.IssuedOn,l.SupersededAtUtc,
                CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dvld.DetainedLicenses x WHERE x.LicenseId=l.LicenseId AND x.ReleasedAtUtc IS NULL)
                                 THEN 1 ELSE 0 END) AS Detained
            FROM dvld.Licenses l WITH(UPDLOCK,HOLDLOCK) JOIN dvld.Drivers d ON d.DriverId=l.DriverId
            JOIN dvld.LicenseClasses c ON c.LicenseClassId=l.LicenseClassId WHERE l.LicenseId=@id
            """, Id("id",id));
        public Row LockDriver(int person) => One("SELECT DriverId FROM dvld.Drivers WITH(UPDLOCK,HOLDLOCK) WHERE PersonId=@person", Id("person",person));
        public Row LockDetention(int id) => One("""
            SELECT LicenseId,ReleasedAtUtc FROM dvld.DetainedLicenses WITH(UPDLOCK,HOLDLOCK) WHERE DetentionId=@id
            """, Id("id",id));
        public Row ClassByCode(string code) => One("""
            SELECT LicenseClassId,MinimumAge,ValidityYears,DefaultIssueFee,CurrencyCode,IsActive
            FROM dvld.LicenseClasses WHERE ClassCode=@code
            """, V("code",code,24));
        public Row ClassById(int id) => One("""
            SELECT LicenseClassId,MinimumAge,ValidityYears,DefaultIssueFee,CurrencyCode,IsActive
            FROM dvld.LicenseClasses WHERE LicenseClassId=@id
            """, Small("id",id));
        public bool HasLocalRoot(int person, int licenseClass) => One("""
            SELECT CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dvld.Licenses l JOIN dvld.Drivers d ON d.DriverId=l.DriverId
                WHERE d.PersonId=@person AND l.LicenseClassId=@class AND l.PreviousLicenseId IS NULL) THEN 1 ELSE 0 END) AS Found
            """, Id("person",person), Small("class",licenseClass)).Get<bool>("Found");
        public int InsertApplication(int person, string type, int licenseClass, int actor, DateTime now, string notes) => Identity("""
            INSERT dvld.Applications(PersonId,ApplicationTypeCode,LicenseClassId,ApplicationFee,CurrencyCode,Notes,
                    CreatedByUserId,CreatedAtUtc,StatusChangedByUserId,StatusChangedAtUtc)
            SELECT @person,ApplicationTypeCode,@class,DefaultFee,CurrencyCode,@notes,@actor,@now,@actor,@now
            FROM dvld.ApplicationTypes WHERE ApplicationTypeCode=@type AND IsActive=1;
            IF @@ROWCOUNT<>1 THROW 51109,'This application service is unavailable.',1;
            """, Id("person",person), V("type",type,24), Small("class",licenseClass), Id("actor",actor), Time("now",now), N("notes",notes,1200));
        public void AddLocalSubtype(int app) => Execute("INSERT dvld.LocalDrivingLicenseApplications(ApplicationId) VALUES(@app)", Id("app",app));
        public void AddRenewalSource(int app, int license) => Execute("INSERT dvld.RenewalRequests(ApplicationId,LicenseId) VALUES(@app,@license)", Id("app",app), Id("license",license));
        public int? RenewalSource(int app) => One("SELECT LicenseId FROM dvld.RenewalRequests WHERE ApplicationId=@app", Id("app",app))?.Get<int>("LicenseId");
        public bool HasPendingRenewal(int license) => One("""
            SELECT TOP(1) a.ApplicationId FROM dvld.RenewalRequests r
            JOIN dvld.Applications a ON a.ApplicationId=r.ApplicationId
            WHERE r.LicenseId=@id AND a.StatusCode='PENDING'
            """, Id("id", license)) != null;
        public void CloseAppointments(int app) => Execute("""
            UPDATE dvld.TestAppointments SET AppointmentStatus='CANCELLED' WHERE ApplicationId=@app AND AppointmentStatus='OPEN'
            """, Id("app",app));
        public void Transition(int app, string status, int actor, DateTime time) => Execute("""
            UPDATE dvld.Applications SET StatusCode=@status,StatusChangedAtUtc=@now,StatusChangedByUserId=@actor
            WHERE ApplicationId=@app AND StatusCode='PENDING';
            IF @@ROWCOUNT<>1 THROW 51109,'This application is no longer pending.',1;
            """, Id("app",app), V("status",status,12), Id("actor",actor), Time("now",time));

        public List<Row> RequiredTests(int app) => Query("""
            SELECT r.TestTypeCode, r.SequenceNumber, CONVERT(bit,CASE WHEN EXISTS (
                SELECT 1 FROM dvld.TestAppointments t JOIN dvld.Tests result ON result.AppointmentId=t.AppointmentId
                WHERE t.ApplicationId=a.ApplicationId AND t.TestTypeCode=r.TestTypeCode AND result.Passed=1)
                THEN 1 ELSE 0 END) AS Passed
            FROM dvld.Applications a JOIN dvld.ApplicationTypeTests r ON r.ApplicationTypeCode=a.ApplicationTypeCode
            WHERE a.ApplicationId=@app ORDER BY r.SequenceNumber
            """, Id("app",app));
        public Row LatestAttempt(int app, string stage) => One("""
            SELECT TOP(1) t.AppointmentId,t.AttemptNumber,t.AppointmentStatus,r.Passed
            FROM dvld.TestAppointments t LEFT JOIN dvld.Tests r ON r.AppointmentId=t.AppointmentId
            WHERE t.ApplicationId=@app AND t.TestTypeCode=@stage ORDER BY t.AttemptNumber DESC
            """, Id("app",app), V("stage",stage,16));
        public Row Appointment(int id) => One("""
            SELECT ApplicationId,ScheduledAtUtc,AppointmentStatus FROM dvld.TestAppointments WHERE AppointmentId=@id
            """, Id("id",id));
        public int InsertAppointment(int app, string stage, int attempt, int? previous, DateTime booked, DateTime schedule, int actor, string notes) => Identity("""
            INSERT dvld.TestAppointments(ApplicationId,TestTypeCode,AttemptNumber,PreviousAppointmentId,BookedAtUtc,
                ScheduledAtUtc,TestFee,CurrencyCode,BookedByUserId,Notes)
            SELECT @app,TestTypeCode,@attempt,@previous,@book,@when,DefaultFee,CurrencyCode,@actor,@notes
            FROM dvld.TestTypes WHERE TestTypeCode=@stage;
            """, Id("app",app), V("stage",stage,16), Small("attempt",attempt), Id("previous",previous),
            Time("book",booked), Time("when",schedule), Id("actor",actor), N("notes",notes,1200));
        public void InsertResult(int appointment, bool pass, int? score, DateTime taken, DateTime recorded, int actor, string notes) => Execute("""
            INSERT dvld.Tests(AppointmentId,Passed,TakenAtUtc,RecordedAtUtc,RecordedByUserId,ResultNotes,Score)
            VALUES(@id,@passed,@taken,@recorded,@actor,@notes,@score)
            """, Id("id",appointment), Bit("passed",pass), Tiny("score",score), Time("taken",taken),
            Time("recorded",recorded), Id("actor",actor), N("notes",notes,1200));

        public int InsertDriver(int person, DateTime now) =>
            Identity("INSERT dvld.Drivers(PersonId,RegisteredAtUtc) VALUES(@person,@now);", Id("person",person), Time("now",now));
        public void Supersede(int license, DateTime now) => Execute("""
            UPDATE dvld.Licenses SET SupersededAtUtc=@now WHERE LicenseId=@id AND SupersededAtUtc IS NULL;
            IF @@ROWCOUNT<>1 THROW 51109,'The local license has already been superseded.',1;
            """, Id("id",license), Time("now",now));
        public int InsertLicense(int app, int driver, int licenseClass, int? previous, DateTime issued, DateTime expires, decimal fee, string currency) =>
            Identity("""
                INSERT dvld.Licenses(ApplicationId,DriverId,LicenseClassId,PreviousLicenseId,IssuedOn,ExpiresOn,IssueFee,CurrencyCode)
                VALUES(@app,@driver,@class,@previous,@issued,@expires,@fee,@currency);
                """, Id("app",app), Id("driver",driver), Small("class",licenseClass), Id("previous",previous),
                Day("issued",issued), Day("expires",expires), Amount("fee",fee), Code("currency",currency,3));
        public Row LastInternational(int driver) => One("""
            SELECT TOP(1) i.InternationalLicenseId,i.ExpiresOn,i.ReplacedAtUtc
            FROM dvld.InternationalLicenses i JOIN dvld.Licenses l ON l.LicenseId=i.LocalLicenseId
            WHERE l.DriverId=@driver ORDER BY i.IssuedOn DESC,i.InternationalLicenseId DESC
            """, Id("driver",driver));
        public void ReplaceInternational(int old, DateTime now) => Execute("""
            UPDATE dvld.InternationalLicenses SET ReplacedAtUtc=@now WHERE InternationalLicenseId=@old AND ReplacedAtUtc IS NULL;
            IF @@ROWCOUNT<>1 THROW 51109,'The international license is no longer current.',1;
            """, Id("old",old), Time("now",now));
        public int InsertInternational(int app, int local, int? previous, DateTime issued, DateTime expires) =>
            Identity("""
                INSERT dvld.InternationalLicenses(ApplicationId,LocalLicenseId,PreviousInternationalLicenseId,IssuedOn,ExpiresOn)
                VALUES(@app,@local,@previous,@issued,@expires);
                """, Id("app",app), Id("local",local), Id("previous",previous), Day("issued",issued), Day("expires",expires));
        public int InsertDetention(int local, int actor, DateTime now, string reason, decimal fine, string currency) =>
            Identity("""
                INSERT dvld.DetainedLicenses(LicenseId,DetainedAtUtc,DetainedByUserId,Reason,FineAmount,FineCurrencyCode)
                VALUES(@local,@now,@actor,@reason,@fine,@currency);
                """, Id("local",local), Time("now",now), Id("actor",actor), N("reason",reason,500), Amount("fine",fine), Code("currency",currency,3));
        public void Release(int id, int app, int actor, DateTime now) => Execute("""
            UPDATE dvld.DetainedLicenses SET ReleasedAtUtc=@now,ReleasedByUserId=@actor,ReleaseApplicationId=@app
            WHERE DetentionId=@id AND ReleasedAtUtc IS NULL;
            IF @@ROWCOUNT<>1 THROW 51109,'This detention has already been released.',1;
            """, Id("id",id), Id("app",app), Id("actor",actor), Time("now",now));

        public void SaveApplicationType(string code, decimal fee, string currency, bool active) => Execute("""
            UPDATE dvld.ApplicationTypes SET DefaultFee=@fee,CurrencyCode=@currency,IsActive=@active WHERE ApplicationTypeCode=@code
            """, V("code",code,24), Amount("fee",fee), Code("currency",currency,3), Bit("active",active));
        public void SaveTestType(string code, decimal fee, string currency) => Execute("""
            UPDATE dvld.TestTypes SET DefaultFee=@fee,CurrencyCode=@currency WHERE TestTypeCode=@code
            """, V("code",code,16), Amount("fee",fee), Code("currency",currency,3));
        public void SaveClass(string code, string name, int age, int years, decimal fee, string currency, bool active) => Execute("""
            UPDATE dvld.LicenseClasses SET ClassName=@name,MinimumAge=@age,ValidityYears=@years,DefaultIssueFee=@fee,CurrencyCode=@currency,IsActive=@active
            WHERE ClassCode=@code
            """, V("code",code,24), N("name",name,100), Tiny("age",age), Tiny("years",years),
            Amount("fee",fee), Code("currency",currency,3), Bit("active",active));
        public void SaveSettings(int activity, bool feedback, string office, int validity, string currency) => Execute("""
            UPDATE dvld.SystemSettings SET OfficeName=@office,RecentActivityLimit=@activity,ShowSuccessDialogs=@feedback,
                InternationalValidityYears=@validity,DefaultCurrencyCode=@currency WHERE SettingsId=1
            """, N("office",office,100), Tiny("activity",activity), Bit("feedback",feedback), Tiny("validity",validity), Code("currency",currency,3));
    }
}
