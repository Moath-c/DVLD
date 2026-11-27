using System;
using System.Configuration;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Presentation.Features.Accounts;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Theme.LoadPreference();
            Application.ThreadException += (_, e) =>
            {
                if (e.Exception is SessionExpiredException && Application.OpenForms.OfType<WorkspaceForm>().FirstOrDefault() is WorkspaceForm window)
                    window.EndSession(e.Exception.Message);
                else
                    EditDialog.ShowMessage(Form.ActiveForm, "DVLD",
                        e.Exception is BusinessException ? e.Exception.Message : "DVLD could not complete this operation.");
            };
            try
            {
                string connection = Environment.GetEnvironmentVariable("DVLD_CONNECTION_STRING")
                    ?? ConfigurationManager.ConnectionStrings["DVLD"]?.ConnectionString;
                var session = new WorkspaceService(connection);
                if (Array.Exists(args, argument => argument == "--provision-admin"))
                {
                    Provision(session);
                    return;
                }
                while (true)
                {
                    using (var login = new LoginForm(session))
                        if (login.ShowDialog() != DialogResult.OK)
                            return;

                    var initialPage="dashboard";
                    while (true)
                    {
                        using var window = new WorkspaceForm(session,initialPage);
                        Application.Run(window);
                        if (window.ReopenForTheme)
                        {
                            initialPage="settings";
                            continue;
                        }
                        if (!window.SignedOut)
                        {
                            session.SignOut();
                            return;
                        }
                        break;
                    }
                }
            }
            catch (Exception e) when (e is BusinessException or ConfigurationErrorsException)
            {
                EditDialog.ShowMessage(null, "DVLD startup", e is BusinessException ? e.Message : "Check the DVLD connection configuration.");
            }
        }

        private static void Provision(WorkspaceService session)
        {
            using var dialog = new EditDialog("Provision first administrator", "Provide a new administrator's person record and credentials.",
                "&Create administrator", 605);
            var name = dialog.TextField("&Full name");
            var national = dialog.TextField("&National number");
            var birth = new BirthDateInput();
            dialog.AddField("&Birth date (dd/MM/yyyy)", birth);
            var nationality = new NationalityInput(session.ProvisioningCountries(), "JO");
            dialog.AddField("Nationalit&y", nationality);
            var username = dialog.TextField("&Username");
            var password = dialog.TextField("&Password", password: true);
            var confirmation = dialog.TextField("&Confirm password", password: true);
            dialog.SaveChanges = () =>
            {
                if (password.Text != confirmation.Text)
                    throw new BusinessException("The passwords must match.");
                session.ProvisionAdministrator(new Person
                {
                    Name = name.Text, NationalNumber = national.Text, BirthDate = birth.ReadDate(), Country = nationality.ReadCode()
                }, username.Text, password.Text);
            };
            if (dialog.ShowDialog() == DialogResult.OK)
            {
                password.Clear();
                confirmation.Clear();
                EditDialog.ShowMessage(null, "Administrator created", "The administrator can now sign in through the normal DVLD window.");
            }
        }
    }
}
