using System;
using System.Linq;
using System.Net.Mail;
using System.Collections.Generic;
using DVLD.DataAccess;

namespace DVLD.Business
{
    public sealed partial class WorkspaceService
    {
        public void SignIn(string username, string password)
        {
            ClearSession();
            string name=username?.Trim() ?? "";
            Row account = Read(repo => repo.BeginSignIn(name.Length is >= 3 and <= 80 ? name : null));
            bool correct=account?.Get<bool>("Throttled") != true && CheckPassword(password,account);
            const string failure = "Invalid username or password, or the account is inactive. After repeated attempts, wait one minute and try again.";
            Require(correct && account.Get<bool>("IsActive") && account.Get<bool>("PersonAvailable"), failure);
            int id=account.Get<int>("UserId");
            Guid version = account.Get<Guid>("SessionVersion");
            try
            {
                Translate(()=>database.Write(repo=>
                {
                    repo.AccountLock(exclusive:false);
                    var actor = Found(repo.Session(id, version), failure);
                    Require(actor.Get<bool>("IsActive") && actor.Get<bool>("PersonAvailable"), failure);
                    repo.ClearSignInFailures(id, version);
                    Log(repo,actor,"SIGNED_IN","ACCOUNT",id);
                    return true;
                }));
                actorId=id;
                sessionVersion=version;
                Reload();
            }
            catch
            {
                ClearSession();
                throw;
            }
        }

        public void SignOut()
        {
            try
            {
                if (actorId.HasValue && sessionVersion.HasValue)
                    Translate(()=>database.Write(repo=>
                    {
                        repo.AccountLock(exclusive: false);
                        var actor=repo.Session(actorId.Value, sessionVersion.Value);
                        if (actor?.Get<bool>("IsActive") == true) Log(repo,actor,"SIGNED_OUT","ACCOUNT",actorId.Value);
                        return true;
                    }));
            }
            finally { ClearSession(); }
        }

        private void ClearSession()
        {
            actorId=null;
            sessionVersion=null;
            capabilities.Clear();
            CurrentUser=null;
            Settings=null;
            peopleById.Clear();
            users=[]; Roles=[]; PermissionNames=[]; applications=[]; appointments=[]; drivers=[]; licenses=[];
            internationalLicenses=[]; detentions=[]; ApplicationTypes=[]; TestTypes=[]; Classes=[]; Countries=[];
            DashboardCounts=[]; reportCounts=new Dictionary<string,int>();
            currencies.Clear();
            stages.Clear();
        }

        public IReadOnlyList<CountryOption> ProvisioningCountries() => Read(repo =>
        {
            Require(repo.CanProvision(), "Use an authorized Windows provisioning account.");
            return repo.Countries().Select(r => new CountryOption(r.Get<string>("CountryCode"), r.Get<string>("CountryName"))).ToArray();
        });

        public void ProvisionAdministrator(Person person,string username,string password)
        {
            ValidatePerson(person);
            string name=ValidateUsername(username);
            var material=Passwords.Create(password);
            Translate(()=>database.Write(repo=>
            {
                Require(repo.CanProvision(),"Use an authorized Windows provisioning account.");
                repo.AccountLock();
                Require(repo.AdminCount()==0,"An active administrator already exists. Manage accounts from the application.");
                int personId=repo.InsertPerson(person.NationalNumber,person.Name,person.BirthDate,person.Country,person.Phone,person.Email,person.Address,person.Photo);
                int userId=repo.InsertUser(personId,name);
                repo.AssignRole(userId,Administrator);
                StorePassword(repo,userId,material);
                repo.Audit(userId,name,"BOOTSTRAPPED_ADMIN","ACCOUNT",userId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }));
        }

        private static bool CheckPassword(string password,Row row)
        {
            var hash = row?.Get<byte[]>("PasswordHash");
            try
            {
                return Passwords.Verify(password, hash, row?.Get<byte[]>("PasswordSalt"),
                    row?.Get<string>("PasswordAlgorithm"), row?.Get<string>("AlgorithmParameters"));
            }
            finally
            {
                if (hash != null) Array.Clear(hash, 0, hash.Length);
            }
        }

        private static void StorePassword(SqlRepository repo,int id,(byte[] Hash,byte[] Salt,string Parameters) material)
        {
            try { repo.SaveCredential(id,material.Hash,material.Salt,Passwords.Algorithm,material.Parameters); }
            finally { Array.Clear(material.Hash,0,material.Hash.Length); }
        }

        public void SavePerson(Person entry)
        {
            ValidatePerson(entry);
            entry.Id=Write(ManagePeople,(repo,actor)=>
            {
                bool isNew=entry.Id==0;
                int id=entry.Id;
                Require(!repo.NationalNumberExists(entry.NationalNumber,id),"Another person already has that national number.");
                if (isNew) id=repo.InsertPerson(entry.NationalNumber,entry.Name,entry.BirthDate,entry.Country,entry.Phone,entry.Email,entry.Address,entry.Photo);
                else
                {
                    AvailablePerson(repo,id);
                    repo.UpdatePerson(id,entry.NationalNumber,entry.Name,entry.BirthDate,entry.Country,entry.Phone,entry.Email,entry.Address,entry.Photo);
                }
                Log(repo,actor,isNew?"CREATED":"UPDATED","PERSON",id);
                return id;
            });
        }

        private static void ValidatePerson(Person person)
        {
            Require(person != null,"Select a person.");
            person.Name=Text(person.Name,160,"a full name",true);
            person.NationalNumber=Text(person.NationalNumber,32,"a national number",true);
            Require(person.BirthDate.Date>=new DateTime(1900,1,1) && person.BirthDate.Date<=DateTime.UtcNow.Date,"Enter a valid birth date.");
            person.Phone=Text(person.Phone,40,"the phone number");
            person.Email=Text(person.Email,254,"the email address");
            person.Address=Text(person.Address,500,"the address");
            person.Country=Text(person.Country,2,"the country code");
            Require(person.Country==null || (person.Country.Length==2 && person.Country.All(c=>c is >= 'A' and <= 'Z')),
                "Select a valid country.");
            if (person.Email!=null)
            {
                try { Require(new MailAddress(person.Email).Address==person.Email,"Enter a valid email address."); }
                catch (FormatException) { throw new BusinessException("Enter a valid email address."); }
            }
            using var validated = ProfileImages.Open(person.Photo);
        }

        public void DeletePerson(Person person) => Write(ManagePeople,(repo,actor)=>
        {
            AvailablePerson(repo,person.Id);
            Require(!repo.IsPersonReferenced(person.Id),"This person has linked account, application, or driving records and cannot be deleted.");
            repo.DeletePerson(person.Id);
            Log(repo,actor,"DELETED","PERSON",person.Id);
            return true;
        });

        private static string ValidateUsername(string username)
        {
            string value=Text(username,80,"a username",true);
            Require(value.Length>=3 && !value.Any(char.IsWhiteSpace),"Use at least three characters and no spaces for the username.");
            return value;
        }

        public void SaveUser(UserAccount entry,string initialPassword = null)
        {
            string username=ValidateUsername(entry.Username);
            var requested=(entry.RoleCodes ?? []).Distinct().ToArray();
            Require(requested.Length>0,"Assign at least one role.");
            bool isNew=entry.Id==0;
            var material=isNew?Passwords.Create(initialPassword):default;
            entry.Id=Write(ManageAccounts,(repo,actor)=>
            {
                Require(repo.HasAdministratorRole(actor.Get<int>("UserId")),"Only an administrator can create accounts or modify roles.");
                AvailablePerson(repo,entry.PersonId);
                int id=entry.Id;
                Require(!repo.UsernameExists(username,id),"This username is already in use.");
                if (isNew) id=repo.InsertUser(entry.PersonId,username);
                else
                {
                    var target=Found(repo.Actor(id),"This user is unavailable.");
                    Require(target.Get<int>("PersonId")==entry.PersonId,"An existing account cannot be assigned to a different person.");
                    repo.RenameUser(id,username);
                    repo.ClearRoles(id);
                }
                foreach (string role in requested) repo.AssignRole(id,role);
                if (isNew) StorePassword(repo,id,material);
                Require(repo.AdminCount()>0,"Keep at least one active administrator with a password.");
                Log(repo,actor,isNew?"CREATED":"UPDATED","ACCOUNT",id);
                return id;
            });
        }

        public void SetAccountActive(UserAccount user,bool active) => Write(ManageAccounts,(repo,actor)=>
        {
            Require(user.Id!=actor.Get<int>("UserId"),"You cannot change your own activation.");
            Require(Found(repo.Actor(user.Id),"This account is unavailable.").Get<bool>("PersonAvailable"),"The account owner is unavailable.");
            Require(!repo.HasAdministratorRole(user.Id)||repo.HasAdministratorRole(actor.Get<int>("UserId")),"Only an administrator can manage another administrator.");
            repo.ChangeActivation(user.Id,active);
            Require(repo.AdminCount()>0,"Keep at least one active administrator with a password.");
            Log(repo,actor,active?"ACTIVATED":"DEACTIVATED","ACCOUNT",user.Id);
            return true;
        });

        public void SavePermissions(UserRole role,string[] permissions) => Write(ManageAccounts,(repo,actor)=>
        {
            Require(repo.HasAdministratorRole(actor.Get<int>("UserId")),"Only an administrator can configure permissions.");
            Require(role.Code!=Administrator,"Administrator permissions are fixed to preserve administrative access.");
            repo.ClearPermissions(role.Code);
            foreach (string permission in permissions.Distinct()) repo.AssignPermission(role.Code,permission);
            Log(repo,actor,"PERMISSIONS_CHANGED","ROLE",role.Code);
            return true;
        });

        public void ChangeOwnPassword(string current,string password)
        {
            Require(!string.Equals(current, password, StringComparison.Ordinal), "Choose a password different from your current password.");
            string username = ReadSession((_, actor) => actor.Get<string>("Username"));
            var account = Read(repo => repo.BeginSignIn(username));
            Require(account?.Get<bool>("Throttled") != true && CheckPassword(current, account),
                "The current password is incorrect. After repeated attempts, wait one minute and try again.");
            var material=Passwords.Create(password);
            Translate(()=>database.Write(repo=>
            {
                repo.AccountLock();
                var actor=RequireActor(repo);
                int id=actor.Get<int>("UserId");
                StorePassword(repo,id,material);
                Log(repo,actor,"PASSWORD_CHANGED","ACCOUNT",id);
                return true;
            }));
            ClearSession();
        }

        public void ResetPassword(UserAccount target,string password)
        {
            var material=Passwords.Create(password);
            Write(ManageAccounts,(repo,actor)=>
            {
                int id=actor.Get<int>("UserId");
                Require(target.Id!=id,"Use Change password for your own account.");
                Require(repo.Actor(target.Id)!=null,"This account is unavailable.");
                Require(!repo.HasAdministratorRole(target.Id)||repo.HasAdministratorRole(id),"Only an administrator can reset another administrator's password.");
                StorePassword(repo,target.Id,material);
                Log(repo,actor,"PASSWORD_RESET","ACCOUNT",target.Id);
                return true;
            });
        }
    }
}
