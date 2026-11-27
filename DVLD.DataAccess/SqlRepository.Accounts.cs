using System;

namespace DVLD.DataAccess
{
    public sealed partial class SqlRepository
    {
        public Row BeginSignIn(string username) => One("EXEC dvld.BeginSignIn @Username=@name", N("name", username, 80));
        public Row Session(int user, Guid version) => One("EXEC dvld.ReadSession @UserId=@id,@Version=@version",
            Id("id", user), P("version", System.Data.SqlDbType.UniqueIdentifier, version));
        public void ClearSignInFailures(int user, Guid version) => Execute("EXEC dvld.ClearSignInFailures @UserId=@id,@Version=@version",
            Id("id", user), P("version", System.Data.SqlDbType.UniqueIdentifier, version));

        public System.Collections.Generic.List<Row> EffectivePermissions(int user) => Query("""
            SELECT DISTINCT p.PermissionCode FROM dvld.UserRoles ur JOIN dvld.RolePermissions rp ON rp.RoleId=ur.RoleId
            JOIN dvld.Permissions p ON p.PermissionId=rp.PermissionId WHERE ur.UserId=@id
            """, Id("id", user));

        public Row Actor(int id) => One("""
            SELECT u.UserId,u.PersonId,u.Username,u.IsActive,
                CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dvld.People p WHERE p.PersonId=u.PersonId AND p.ArchivedAtUtc IS NULL)
                                  THEN 1 ELSE 0 END) AS PersonAvailable
            FROM dvld.Users u WHERE u.UserId=@id
            """, Id("id",id));
        public bool HasPermission(int user, string permission) => One("""
            SELECT CONVERT(bit,CASE WHEN EXISTS (
                SELECT 1 FROM dvld.UserRoles ur JOIN dvld.RolePermissions rp ON rp.RoleId=ur.RoleId
                JOIN dvld.Permissions p ON p.PermissionId=rp.PermissionId
                WHERE ur.UserId=@id AND p.PermissionCode=@permission) THEN 1 ELSE 0 END) AS Allowed
            """, Id("id",user), V("permission",permission,32)).Get<bool>("Allowed");

        public void AccountLock(bool exclusive=true) => Execute("""
            DECLARE @result int;
            EXEC @result=sys.sp_getapplock @Resource=N'DVLD.Accounts', @LockMode=@mode, @LockOwner='Transaction', @LockTimeout=5000;
            IF @result < 0 THROW 51109,'The account registry is busy. Try again.',1;
            """, N("mode",exclusive?"Exclusive":"Shared",32));
        public bool CanProvision() => One("""
            SELECT CONVERT(bit,CASE WHEN IS_ROLEMEMBER('db_owner')=1 OR IS_ROLEMEMBER('dvld_provisioner')=1
                THEN 1 ELSE 0 END) AS Allowed
            """).Get<bool>("Allowed");
        public int AdminCount() => One("EXEC dvld.ActiveAdministratorCount").Get<int>("Total");

        public bool NationalNumberExists(string number,int excluding) => One("""
            SELECT TOP(1) PersonId FROM dvld.People WHERE NationalNumber=@number AND PersonId<>@excluding
            """,N("number",number,32),Id("excluding",excluding))!=null;
        public bool UsernameExists(string name,int excluding) => One("""
            SELECT TOP(1) UserId FROM dvld.Users WHERE Username=@name AND UserId<>@excluding
            """,N("name",name,80),Id("excluding",excluding))!=null;

        public int InsertPerson(string national, string name, DateTime birth, string country, string phone, string email, string address, byte[] photo) =>
            Identity("""
                INSERT dvld.People(NationalNumber,FullName,BirthDate,CountryCode,Phone,Email,MailingAddress,ProfilePhoto)
                VALUES(@national,@name,@birth,@country,@phone,@email,@address,@photo);
                """, N("national",national,32), N("name",name,160), Day("birth",birth), Code("country",country,2),
                N("phone",phone,40), N("email",email,254), N("address",address,500), Bytes("photo",photo,-1));

        public void UpdatePerson(int id, string national, string name, DateTime birth, string country, string phone, string email, string address, byte[] photo) =>
            Execute("""
                UPDATE dvld.People SET NationalNumber=@national,FullName=@name,BirthDate=@birth,CountryCode=@country,
                    Phone=@phone,Email=@email,MailingAddress=@address,ProfilePhoto=@photo
                WHERE PersonId=@id AND ArchivedAtUtc IS NULL;
                IF @@ROWCOUNT<>1 THROW 51109,'This person is no longer available.',1;
                """, Id("id",id), N("national",national,32), N("name",name,160), Day("birth",birth), Code("country",country,2),
                N("phone",phone,40), N("email",email,254), N("address",address,500), Bytes("photo",photo,-1));

        public bool IsPersonReferenced(int person) => One("""
            SELECT CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dvld.Users WHERE PersonId=@person)
               OR EXISTS (SELECT 1 FROM dvld.Applications WHERE PersonId=@person)
               OR EXISTS (SELECT 1 FROM dvld.Drivers WHERE PersonId=@person) THEN 1 ELSE 0 END) AS Referenced
            """, Id("person",person)).Get<bool>("Referenced");

        public void DeletePerson(int id) => Execute("""
            DELETE dvld.People WHERE PersonId=@id AND ArchivedAtUtc IS NULL;
            IF @@ROWCOUNT<>1 THROW 51109,'This person is no longer available.',1;
            """, Id("id",id));

        public int InsertUser(int person, string username) => Identity("""
            INSERT dvld.Users(PersonId,Username,IsActive) VALUES(@person,@username,1);
            """, Id("person",person), N("username",username,80));
        public void RenameUser(int user, string username) => Execute("UPDATE dvld.Users SET Username=@username WHERE UserId=@user", Id("user",user), N("username",username,80));
        public void ChangeActivation(int id, bool active) => Execute("EXEC dvld.SetUserActivation @UserId=@id,@Active=@active", Id("id",id), Bit("active",active));
        public void ClearRoles(int user) => Execute("DELETE dvld.UserRoles WHERE UserId=@user", Id("user",user));
        public void AssignRole(int user, string code) => Execute("""
            INSERT dvld.UserRoles(UserId,RoleId) SELECT @user,RoleId FROM dvld.Roles WHERE RoleCode=@code;
            IF @@ROWCOUNT<>1 THROW 51109,'The role no longer exists.',1;
            """, Id("user",user), V("code",code,32));

        public bool HasAdministratorRole(int user) => One("""
            SELECT CONVERT(bit,CASE WHEN EXISTS (SELECT 1 FROM dvld.UserRoles ur JOIN dvld.Roles r ON r.RoleId=ur.RoleId
                WHERE ur.UserId=@id AND r.RoleCode='ADMINISTRATOR') THEN 1 ELSE 0 END) AS Allowed
            """, Id("id",user)).Get<bool>("Allowed");

        public void SaveCredential(int user, byte[] hash, byte[] salt, string algorithm, string parameters) =>
            Execute("EXEC dvld.WriteCredential @UserId=@user,@Hash=@hash,@Salt=@salt,@Algorithm=@algorithm,@Parameters=@params",
                Id("user",user), Bytes("hash",hash,128), Bytes("salt",salt,64), V("algorithm",algorithm,40), N("params",parameters,1000));

        public void ClearPermissions(string role) => Execute("""
            DELETE rp FROM dvld.RolePermissions rp JOIN dvld.Roles r ON r.RoleId=rp.RoleId WHERE r.RoleCode=@role
            """, V("role",role,32));

        public void AssignPermission(string role, string permission) => Execute("""
            INSERT dvld.RolePermissions(RoleId,PermissionId)
            SELECT r.RoleId,p.PermissionId FROM dvld.Roles r CROSS JOIN dvld.Permissions p
            WHERE r.RoleCode=@role AND p.PermissionName=@permission;
            IF @@ROWCOUNT<>1 THROW 51109,'Select a valid role and permission.',1;
            """, V("role",role,32), N("permission",permission,100));

        public void Audit(int? actor, string name, string action, string entity, string key, string details = null) =>
            Execute("""
                INSERT dvld.AuditLogs(ActorUserId,ActorName,ActionCode,EntityType,EntityKey,Details)
                VALUES(@actor,@name,@action,@entity,@key,@details)
                """, Id("actor",actor), N("name",name,80), V("action",action,48), V("entity",entity,48), N("key",key,80), N("details",details,1200));
    }
}
