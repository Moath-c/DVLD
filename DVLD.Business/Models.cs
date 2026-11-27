using System;

namespace DVLD.Business
{
    public enum ApplicationState { Pending, Completed, Cancelled }
    public enum TestStage { Vision, Written, Practical }
    public enum TestOutcome { Scheduled, Passed, Failed, Closed }
    public enum LicenseCondition { Current, Detained, Superseded }
    public enum LocalService { Renewal, LostReplacement, DamagedReplacement }

    public class BusinessException(string message) : Exception(message) { }
    public sealed class SessionExpiredException() : BusinessException("Your session has ended. Sign in again.") { }

    public sealed class Person
    {
        public int Id { get; set; }
        public string NationalNumber { get; set; }
        public string Name { get; set; }
        public DateTime BirthDate { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }
        public string Address { get; set; }
        public byte[] Photo { get; set; }
        public string Country { get; set; }
        public bool Archived { get; set; }
        public bool HasPhoto { get; set; }
    }

    public sealed class UserAccount
    {
        public int Id { get; set; }
        public int PersonId { get; set; }
        public string Username { get; set; }
        public string Role { get; set; }
        public bool Active { get; set; }
        public string[] RoleCodes { get; set; } = [];
    }

    public sealed class UserRole(string code, string name, params string[] permissions)
    {
        public string Name { get; } = name;
        public string Code { get; } = code;
        public string[] Permissions { get; set; } = permissions;
    }

    public sealed class ServiceType(string code, string name, decimal fee, string currency)
    {
        public string Code { get; } = code;
        public string Name { get; } = name;
        public decimal Fee { get; set; } = fee;
        public string Currency { get; set; } = currency;
        public bool Active { get; set; } = true;
    }

    public sealed class LicenseClass(string code, string name, int years, decimal fee)
    {
        public string Code { get; } = code;
        public string Name { get; set; } = name;
        public int Years { get; set; } = years;
        public decimal Fee { get; set; } = fee;
        public string Currency { get; set; }
        public int MinimumAge { get; set; }
        public bool Active { get; set; }
        public string Display => $"{Code} · {Name}";
    }

    public sealed class LicenseApplication
    {
        public string ApplicantName { get; set; }
        public int Id { get; set; }
        public int PersonId { get; set; }
        public string Type { get; set; }
        public string TypeCode { get; set; }
        public int? PredecessorId { get; set; }
        public string ClassCode { get; set; }
        public DateTime Created { get; set; }
        public ApplicationState Status { get; set; }
        public decimal Fee { get; set; }
        public string Currency { get; set; }
        public string Notes { get; set; }
    }

    public sealed class TestAppointment
    {
        public string ApplicantName { get; set; }
        public int Id { get; set; }
        public int ApplicationId { get; set; }
        public TestStage Stage { get; set; }
        public DateTime ScheduledFor { get; set; }
        public TestOutcome Outcome { get; set; }
        public int? PreviousAppointmentId { get; set; }
        public int? Score { get; set; }
        public int Attempt { get; set; }
        public decimal Fee { get; set; }
        public string Currency { get; set; }
        public string Notes { get; set; }
    }

    public sealed class Driver(int id, int personId, DateTime registered)
    {
        public int Id { get; } = id;
        public int PersonId { get; } = personId;
        public DateTime Registered { get; } = registered;
    }

    public sealed class LocalLicense
    {
        public int Id { get; set; }
        public int DriverId { get; set; }
        public string ClassCode { get; set; }
        public int ApplicationId { get; set; }
        public int? PreviousLicenseId { get; set; }
        public DateTime Issued { get; set; }
        public DateTime Expires { get; set; }
        public LicenseCondition Condition { get; set; }
        public string Reason { get; set; }
        public decimal IssuanceFee { get; set; }
        public string Currency { get; set; }
        public string Status => Condition switch
        {
            LicenseCondition.Current => Expires.Date < DateTime.UtcNow.Date ? "Expired" :
                Issued.Date > DateTime.UtcNow.Date ? "Not effective" : "Active",
            _ => Condition.ToString()
        };
    }

    public sealed class InternationalLicense
    {
        public int Id { get; set; }
        public int LocalLicenseId { get; set; }
        public int? PreviousId { get; set; }
        public bool Replaced { get; set; }
        public int DriverId { get; set; }
        public int ApplicationId { get; set; }
        public DateTime Issued { get; set; }
        public DateTime Expires { get; set; }
        public string Status => Replaced ? "Superseded" : Expires.Date < DateTime.UtcNow.Date ? "Expired" :
            Issued.Date > DateTime.UtcNow.Date ? "Not effective" : "Active";
    }

    public sealed class Detention
    {
        public int Id { get; set; }
        public int LicenseId { get; set; }
        public DateTime DetainedOn { get; set; }
        public string Reason { get; set; }
        public decimal Fine { get; set; }
        public string Currency { get; set; }
        public string DetainedBy { get; set; }
        public DateTime? ReleasedOn { get; set; }
        public string ReleasedBy { get; set; }
        public int? ReleaseApplicationId { get; set; }
        public string Status => ReleasedOn.HasValue ? "Released" : "Detained";
    }

    public sealed class Activity(DateTime time, string actor, string area, string description, string reference)
    {
        public DateTime Time { get; } = time;
        public string Actor { get; } = actor;
        public string Area { get; } = area;
        public string Description { get; } = description;
        public string Reference { get; } = reference;
    }

    public sealed class OfficeSettings
    {
        public int RecentActivityLimit { get; set; } = 6;
        public bool ShowSuccessDialogs { get; set; } = true;
        public string OfficeName { get; set; } = "Central Service Office";
        public int InternationalYears { get; set; } = 1;
        public string Currency { get; set; }
    }

    public sealed class CountryOption(string code, string name)
    {
        public string Code { get; } = code;
        public string Name { get; } = name;
    }

    public sealed class StatusEvent(ApplicationState state, DateTime time, string actor)
    {
        public ApplicationState State { get; } = state;
        public DateTime Time { get; } = time;
        public string Actor { get; } = actor;
    }
}
