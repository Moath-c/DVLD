using System;
using System.IO;
using System.Security;
using System.Windows.Forms;
using DVLD.Business;
using DVLD.Presentation.Controls;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildSettings()
        {
            var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var sections = Theme.Table();
            sections.Dock = DockStyle.Top;
            sections.AutoSize = true;
            sections.Controls.Add(SettingsSection("Application settings", "Control dashboard activity and confirmation feedback.",
                "Edit application settings", () => EditSettings(false), canEdit: session.Can(WorkspaceService.ManageSettings)), 0, 0);
            sections.Controls.Add(SettingsSection("Account settings", $"{session.CurrentUser.Username} · {session.CurrentUser.Role}",
                "Open my profile", ShowCurrentProfile, "Change password", () => ChangePassword(session.CurrentUser)), 0, 1);
            sections.Controls.Add(SettingsSection("System configuration", $"Office: {session.Settings.OfficeName}   ·   International validity: {session.Settings.InternationalYears} year(s)",
                "Edit system configuration", () => EditSettings(true), canEdit: session.Can(WorkspaceService.ManageSettings)), 0, 2);
            sections.Controls.Add(SettingsSection("Appearance", $"This Windows profile uses the {(Theme.Dark?"Dark":"Light")} theme.",
                "Switch to light", () => ChangeTheme(false), "Switch to dark", () => ChangeTheme(true)),0,3);
            panel.Controls.Add(sections);
            return panel;
        }

        private void ChangeTheme(bool dark)
        {
            if (Theme.Dark==dark) return;
            try { Theme.SavePreference(dark); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                ShowFailure("DVLD could not save the theme for this Windows profile.");
                return;
            }
            ReopenForTheme=true;
            Close();
        }

        private static Control SettingsSection(string title, string description, string first, Action firstAction, string second = null, Action secondAction = null, bool canEdit = true)
        {
            var card = Theme.Table();
            card.AutoSize = true;
            card.Padding = new Padding(16, 12, 16, 8);
            card.Margin = new Padding(0, 0, 0, 10);
            card.BackColor = Theme.Surface;
            card.Controls.Add(Theme.Label(title, Theme.SubheadingFont), 0, 0);
            card.Controls.Add(Theme.Label(description, Theme.BodyFont, Theme.Muted), 0, 1);
            var actions = Theme.Flow();
            actions.Margin = new Padding(0, 6, 0, 0);
            var button = DashboardAction(first, firstAction);
            button.Enabled = canEdit;
            actions.Controls.Add(button);
            if (second != null)
                actions.Controls.Add(DashboardAction(second, secondAction));
            card.Controls.Add(actions, 0, 2);
            return card;
        }

        private void EditSettings(bool system)
        {
            var settings = session.Settings;
            using var dialog = new EditDialog(system ? "System configuration" : "Application settings", "Settings apply to this office.", height: 430);
            if (system)
            {
                var officeName = dialog.TextField("&Office name", settings.OfficeName);
                officeName.MaxLength = 100;
                var years = dialog.Number("&International license validity (years)", settings.InternationalYears, 5, 1);
                var currency = dialog.Choice("&Default currency", session.Currencies, current: settings.Currency);
                dialog.SaveChanges = () => session.SaveSettings(settings.RecentActivityLimit, settings.ShowSuccessDialogs,
                    EditDialog.Required(officeName, "an office name"), (int)years.Value, (string)currency.SelectedItem);
            }
            else
            {
                var activity = dialog.Number("&Recent activity rows", settings.RecentActivityLimit, 25, 3);
                var success = new CheckBox { Text = "Show &success dialogs", Checked = settings.ShowSuccessDialogs, AutoSize = true };
                dialog.AddContent(success);
                dialog.SaveChanges = () => session.SaveSettings((int)activity.Value, success.Checked, settings.OfficeName, settings.InternationalYears, settings.Currency);
            }
            Save(dialog, "Settings updated.", () => Navigate("settings"));
        }
    }
}
