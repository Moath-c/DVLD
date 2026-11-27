using System;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildUsers()
        {
            var page = new GridPage<UserAccount>(() => session.Users.OrderBy(item => item.Username),
                [
                    new("ID", item => item.Id, 55), new("Username", item => item.Username, 120),
                    new("Person", item => session.Person(item.PersonId).Name, 155), new("Role", item => item.Role, 120),
                    new("Status", AccountStatus, 100, true)
                ], item => $"{item.Id} {item.Username} {session.Person(item.PersonId).Name} {item.Role}", "Search users by username, person or role",
                AccountStatus, ["Active", "Inactive"]);
            page.AddAction("Add user", () => EditUser(null, page.RefreshRecords), true);
            page.AddAction("Roles and permissions", ManagePermissions);
            page.AddRowAction("View details", ShowUser, true);
            page.AddRowAction("Edit user", user => EditUser(user, page.RefreshRecords));
            page.AddRowAction("Activate / deactivate", user =>
            {
                bool makeActive = !user.Active;
                string verb = makeActive ? "Activate" : "Deactivate";
                if (Confirm($"{verb} {user.Username}?"))
                    Run(() => session.SetAccountActive(user, makeActive), makeActive ? "Account is now active." : "Account is now inactive.", page.RefreshRecords);
            });
            page.AddRowAction("Change or reset password", ChangePassword);
            return page;
        }

        private static string AccountStatus(UserAccount user) => user.Active ? "Active" : "Inactive";

        private void EditUser(UserAccount user, Action refresh)
        {
            using var dialog = new EditDialog(user == null ? "Add user" : "Edit user",
                user == null ? "Select a person and assign at least one role." : "Update the account and its roles.", height: 680);
            var picker = new PersonSearchControl(session.People, user?.PersonId ?? 0, session.WithPhoto) { Enabled = user == null };
            dialog.AddContent(picker);
            var username = dialog.TextField("&Username", user?.Username ?? "");
            var choices = session.Roles.ToArray();
            var roles = new CheckedListBox { Height = 96, CheckOnClick = true, IntegralHeight = false, DisplayMember = nameof(UserRole.Name) };
            foreach (var role in choices)
                roles.Items.Add(role, user?.RoleCodes.Contains(role.Code) == true);
            dialog.AddField("&Roles", roles);
            var password = user == null ? dialog.TextField("&Initial password", password: true) : null;
            var confirmation = user == null ? dialog.TextField("&Confirm password", password: true) : null;
            dialog.SaveChanges = () =>
            {
                var person = user != null ? session.Person(user.PersonId) : picker.RequireSelection();
                string name = EditDialog.Required(username, "a username");
                if (name.Length < 3 || name.Any(char.IsWhiteSpace))
                {
                    username.Focus();
                    throw new BusinessException("Use at least three characters and no spaces for the username.");
                }
                if (password != null && password.Text != confirmation.Text)
                    throw new BusinessException("The passwords must match.");
                session.SaveUser(new UserAccount
                {
                    Id = user?.Id ?? 0,
                    Username = name,
                    PersonId = person.Id,
                    RoleCodes = roles.CheckedItems.Cast<UserRole>().Select(role => role.Code).ToArray()
                }, password?.Text);
                password?.Clear();
                confirmation?.Clear();
            };
            Save(dialog, user == null ? "Account created." : "Account updated.", () => { refresh(); UpdateOffice(); UpdateNavigation(); });
        }

        private void ShowUser(UserAccount user)
        {
            using var dialog = new EditDialog("User details", "", null, 500);
            AddUserDetails(dialog, user);
            dialog.ShowDialog(this);
        }

        private void AddUserDetails(EditDialog dialog, UserAccount user)
        {
            var profile = new PersonCard();
            profile.ShowPerson(session.WithPhoto(session.Person(user.PersonId)));
            dialog.AddContent(profile);
            dialog.AddFacts(("User ID", user.Id.ToString()), ("Username", user.Username), ("Role", user.Role), ("Status", AccountStatus(user)),
                ("Permissions", string.Join(", ", session.Roles.Where(item => user.RoleCodes.Contains(item.Code)).SelectMany(item => item.Permissions).Distinct())));
        }

        private void ShowCurrentProfile()
        {
            using var dialog = new EditDialog("My profile", "", null, 515);
            AddUserDetails(dialog, session.CurrentUser);
            var button = Theme.Button("&Change password");
            button.Click += (_, _) => ChangePassword(session.CurrentUser, dialog);
            var actions = Theme.Flow();
            actions.Controls.Add(button);
            dialog.AddContent(actions);
            dialog.ShowDialog(this);
        }

        private void ChangePassword(UserAccount user) => ChangePassword(user, this);

        private void ChangePassword(UserAccount user, IWin32Window owner)
        {
            bool own = user.Id == session.CurrentUser.Id;
            using var dialog = new EditDialog(own ? "Change password" : "Reset password", $"Choose a new password for {user.Username}.", "&Save password", 470);
            var current = own ? dialog.TextField("&Current password", password: true) : null;
            var password = dialog.TextField("&New password", password: true);
            var repeated = dialog.TextField("C&onfirm password", password: true);
            dialog.SaveChanges = () =>
            {
                if (password.Text != repeated.Text)
                {
                    repeated.Focus();
                    throw new BusinessException("The passwords must match.");
                }
                if (own) session.ChangeOwnPassword(current.Text, password.Text);
                else session.ResetPassword(user, password.Text);
            };
            if (dialog.ShowDialog(owner) == DialogResult.OK)
            {
                password.Clear();
                repeated.Clear();
                current?.Clear();
                if (own)
                {
                    EndSession("Password changed. Sign in again with your new password.");
                    return;
                }
                notice.Text = "Password reset.";
                if (session.Settings.ShowSuccessDialogs)
                    EditDialog.ShowMessage(owner, "DVLD", notice.Text);
            }
        }

        private void ManagePermissions()
        {
            using var dialog = new EditDialog("Roles and permissions", "Edit the permissions for an operational role.", height: 465);
            var role = dialog.Choice("&Role", session.Roles.Where(item => item.Code != "ADMINISTRATOR"), nameof(UserRole.Name));
            var permissions = new CheckedListBox
            {
                CheckOnClick = true,
                Height = 160,
                IntegralHeight = false,
                AccessibleDescription = "Role permission settings"
            };
            permissions.Items.AddRange(session.PermissionNames.ToArray());
            dialog.AddField("&Permissions", permissions);
            void LoadRole()
            {
                var selected = (UserRole)role.SelectedItem;
                for (int index = 0; index < permissions.Items.Count; index++)
                    permissions.SetItemChecked(index, selected.Permissions.Contains((string)permissions.Items[index]));
            }
            role.SelectedIndexChanged += (_, _) => LoadRole();
            LoadRole();
            dialog.SaveChanges = () => session.SavePermissions((UserRole)role.SelectedItem, permissions.CheckedItems.Cast<string>().ToArray());
            Save(dialog, "Role permissions updated.", UpdateNavigation);
        }
    }
}
