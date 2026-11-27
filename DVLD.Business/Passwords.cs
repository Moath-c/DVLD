using System;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace DVLD.Business
{
    internal static class Passwords
    {
        public const string Algorithm = "PBKDF2-HMAC-SHA256";
        private const int WorkFactor = 600000;
        private const int KeyBytes = 32;

        public static (byte[] Hash,byte[] Salt,string Parameters) Create(string password)
        {
            WorkspaceService.Require(password != null && password.Length >= 12 && password.Length <= 128 &&
                !string.IsNullOrWhiteSpace(password), "Use a password of 12 to 128 characters.");
            var salt=new byte[32];
            using (var random=RandomNumberGenerator.Create()) random.GetBytes(salt);
            return (Derive(password,salt,WorkFactor),salt,new JavaScriptSerializer().Serialize(new { iterations=WorkFactor }));
        }

        public static bool Verify(string password,byte[] expected,byte[] salt,string algorithm,string parameters)
        {
            if (password == null || password.Length > 128) return false;
            bool valid = algorithm==Algorithm && expected?.Length==KeyBytes && salt is { Length: >=16 and <=64 };
            int iterations=WorkFactor;
            if (valid)
            {
                try
                {
                    var parsed=new JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string,int>>(parameters);
                    valid=parsed != null && parsed.TryGetValue("iterations",out iterations) && iterations is >= 600000 and <= 2000000;
                }
                catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or FormatException or OverflowException)
                {
                    valid=false;
                }
            }
            byte[] result=Derive(password,valid?salt:new byte[32],valid?iterations:WorkFactor);
            byte[] target=valid?expected:new byte[KeyBytes];
            int difference=0;
            for (int i=0;i<KeyBytes;i++) difference|=result[i]^target[i];
            Array.Clear(result,0,result.Length);
            return valid && difference==0;
        }

        private static byte[] Derive(string password,byte[] salt,int iterations)
        {
            using var derivation=new Rfc2898DeriveBytes(password,salt,iterations,HashAlgorithmName.SHA256);
            return derivation.GetBytes(KeyBytes);
        }
    }
}
