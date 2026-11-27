using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm : Form
    {
        private readonly WorkspaceService session;
        private readonly Panel content;
        private readonly Label title;
        private readonly Label sectionLabel;
        private readonly Label office;
        private readonly Label notice;
        private readonly Dictionary<string, (Button Button, string Title, string Section, Func<Control> View)> destinations = [];
        private string activeDestination;
        private readonly Timer sessionMonitor = new Timer { Interval = 10000 };
        private bool endingSession;
        public bool SignedOut { get; private set; }
        public bool ReopenForTheme { get; private set; }

        public WorkspaceForm(WorkspaceService session,string initialPage="dashboard")
        {
            this.session = session;
            Text = "DVLD | Driving License Management System";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1240, 780);
            MinimumSize = new Size(810, 595);
            Font = Theme.BodyFont;
            ForeColor = Theme.Ink;
            BackColor = Theme.Canvas;

            var root = Theme.Table(2);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 252));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var sidebar = Theme.Table();
            sidebar.BackColor = Theme.Navy;
            sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var brand = Theme.Table(2);
            brand.AutoSize = true;
            brand.Padding = new Padding(17, 20, 10, 19);
            brand.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var mark = Theme.Label("D", Theme.SubheadingFont, Theme.OnAccent);
            mark.AutoSize = false;
            mark.Size = new Size(35, 35);
            mark.BackColor = Theme.Accent;
            mark.TextAlign = ContentAlignment.MiddleCenter;
            brand.Controls.Add(mark, 0, 0);
            var brandText = Theme.Table();
            brandText.AutoSize = true;
            brandText.Controls.Add(Theme.Label("DVLD", Theme.SubheadingFont, Color.White), 0, 0);
            brandText.Controls.Add(Theme.Label("Licensing workspace", Theme.SmallFont, Theme.SidebarText), 0, 1);
            brand.Controls.Add(brandText, 1, 0);
            sidebar.Controls.Add(brand, 0, 0);

            var navScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
            var nav = Theme.Table();
            nav.Dock = DockStyle.Top;
            nav.AutoSize = true;
            nav.Padding = new Padding(9, 0, 9, 4);
            nav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddGroup(nav, "WORKSPACE");
            AddDestination(nav, "dashboard", "&Dashboard", "Dashboard", "Workspace overview", BuildDashboard, "\uE80F");
            AddDestination(nav, "people", "&People", "People", "People and accounts", BuildPeople, "\uE77B");
            AddDestination(nav, "users", "&Users", "Users", "People and accounts", BuildUsers, "\uE716");
            AddGroup(nav, "LICENSING");
            AddDestination(nav, "applications", "&Applications", "Applications", "Licensing operations", BuildApplications, "\uE8A5");
            AddDestination(nav, "tests", "&Tests", "Tests", "Licensing operations", BuildTests, "\uE9D2");
            AddDestination(nav, "drivers", "D&rivers", "Drivers", "Licensing operations", BuildDrivers, "\uE77B");
            AddDestination(nav, "local", "&Local licenses", "Local licenses", "Licensing operations", BuildLocalLicenses, "\uE8C7");
            AddDestination(nav, "international", "&International licenses", "International licenses", "Licensing operations", BuildInternational, "\uE774");
            AddDestination(nav, "detained", "Detai&ned licenses", "Detained licenses", "Licensing operations", BuildDetentions, "\uE72E");
            AddGroup(nav, "ADMINISTRATION");
            AddDestination(nav, "reports", "Reports and acti&vity", "Reports and activity", "Administration", BuildReports, "\uE9D9");
            AddDestination(nav, "settings", "&Settings", "Settings", "Administration", BuildSettings, "\uE713");
            navScroll.Controls.Add(nav);
            sidebar.Controls.Add(navScroll, 0, 1);

            var account = Theme.Table();
            account.AutoSize = true;
            account.Padding = new Padding(12, 10, 12, 8);
            var profile = NavButton("&My profile", "\uE77B");
            profile.Click += (_, _) => ShowCurrentProfile();
            var logout = NavButton("Sign &out", "\uE8AC");
            logout.Click += (_, _) =>
            {
                if (!Confirm("Sign out of DVLD?"))
                    return;
                try { session.SignOut(); }
                catch (BusinessException failure) { ShowFailure(failure.Message); }
                finally { SignedOut = true; Close(); }
            };
            account.Controls.Add(profile, 0, 0);
            account.Controls.Add(logout, 0, 1);
            sidebar.Controls.Add(account, 0, 2);
            root.Controls.Add(sidebar, 0, 0);

            var main = Theme.Table();
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var header = Theme.Table(2);
            header.AutoSize = true;
            header.BackColor = Theme.Surface;
            header.Padding = new Padding(25, 13, 22, 12);
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            sectionLabel = Theme.Label("", Theme.SmallFont, Theme.Accent);
            sectionLabel.Margin = new Padding(0, 0, 0, 1);
            title = Theme.Label("", Theme.HeadingFont);
            title.Margin = Padding.Empty;
            office = Theme.Label("", Theme.SmallFont, Theme.Muted);
            office.Anchor = AnchorStyles.Right;
            office.TextAlign = ContentAlignment.MiddleRight;
            office.MaximumSize = new Size(240, 0);
            header.Controls.Add(sectionLabel, 0, 0);
            header.Controls.Add(title, 0, 1);
            header.Controls.Add(office, 1, 0);
            header.SetRowSpan(office, 2);
            main.Controls.Add(header, 0, 0);

            content = new Panel { Dock = DockStyle.Fill, Margin = new Padding(24, 17, 24, 12) };
            main.Controls.Add(content, 0, 1);
            var status = Theme.Table(2);
            status.AutoSize = true;
            status.Padding = new Padding(24, 5, 24, 6);
            status.BackColor = Theme.Surface;
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            notice = Theme.Label("Ready", Theme.SmallFont, Theme.Muted);
            status.Controls.Add(notice, 0, 0);
            var mode = Theme.Label("DVLD · SQL Server", Theme.SmallFont, Theme.Muted);
            status.Controls.Add(mode, 1, 0);
            main.Controls.Add(status, 0, 2);
            root.Controls.Add(main, 1, 0);
            Controls.Add(root);
            main.SizeChanged += (_, _) => title.Font = main.Width < 700 * DeviceDpi / 96 ? Theme.CompactHeadingFont : Theme.HeadingFont;
            Load += (_, _) => Theme.FitToWorkingArea(this);
            sessionMonitor.Tick += (_, _) => CheckAuthorization();
            Shown += (_, _) => sessionMonitor.Start();
            FormClosed += (_, _) => sessionMonitor.Dispose();
            Navigate(initialPage);
        }

        private static Button NavButton(string text, string icon)
        {
            var button = Theme.Button(text);
            button.Dock = DockStyle.Top;
            button.Font = Theme.NavigationFont;
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Padding = new Padding(32, 0, 2, 0);
            button.Margin = new Padding(0, 1, 0, 1);
            button.MinimumSize = new Size(0, 32);
            button.BackColor = Theme.Navy;
            button.ForeColor = Theme.SidebarText;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Theme.NavySelected;
            button.Paint += (_, args) =>
            {
                using var iconFont = new Font("Segoe MDL2 Assets", 11);
                TextRenderer.DrawText(args.Graphics, icon, iconFont,
                    new Rectangle(10 * button.DeviceDpi / 96, 0, 18 * button.DeviceDpi / 96, button.Height),
                    button.ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            };
            return button;
        }

        private static void AddGroup(TableLayoutPanel nav, string name)
        {
            var label = Theme.Label(name, Theme.SmallFont, Color.FromArgb(164, 183, 212));
            label.Margin = new Padding(9, 9, 0, 4);
            nav.Controls.Add(label, 0, nav.RowCount++);
        }

        private void AddDestination(TableLayoutPanel nav, string id, string label, string heading, string section, Func<Control> build, string icon)
        {
            var button = NavButton(label, icon);
            button.Click += (_, _) => Navigate(id);
            destinations.Add(id, (button, heading, section, build));
            nav.Controls.Add(button, 0, nav.RowCount++);
        }

        private void Navigate(string id)
        {
            session.Reload();
            UpdateNavigation();
            if (!CanNavigate(id))
            {
                ShowFailure("Your role does not permit access to this screen.");
                return;
            }
            if (activeDestination != null)
            {
                var previous = destinations[activeDestination].Button;
                previous.BackColor = Theme.Navy;
                previous.ForeColor = Theme.SidebarText;
            }
            var entry = destinations[id];
            activeDestination = id;
            entry.Button.BackColor = Theme.NavySelected;
            entry.Button.ForeColor = Color.White;
            title.Text = entry.Title;
            sectionLabel.Text = entry.Section.ToUpperInvariant();
            UpdateOffice();
            content.SuspendLayout();
            while (content.Controls.Count > 0)
                content.Controls[0].Dispose();
            var page = entry.View();
            Theme.ApplyNativeInputs(page);
            ProtectGrids(page, PermissionFor(id));
            page.Dock = DockStyle.Fill;
            content.Controls.Add(page);
            content.ResumeLayout();
            page.SelectNextControl(null, true, true, true, false);
        }

        private static string PermissionFor(string id) => id switch
        {
            "people" => WorkspaceService.ManagePeople,
            "users" => WorkspaceService.ManageAccounts,
            "applications" => WorkspaceService.ProcessApplications,
            "tests" => WorkspaceService.RecordTests,
            "drivers" or "local" or "international" or "detained" => WorkspaceService.IssueLicenses,
            "reports" => WorkspaceService.ViewAudit,
            _ => null
        };

        private bool CanNavigate(string id) => PermissionFor(id) is not string permission || session.Can(permission);

        private void ProtectGrids(Control container, string permission)
        {
            if (container is IProtectedGridPage gridPage)
                gridPage.AuthorizeRead = () => session.DemandRead(permission);
            foreach (Control child in container.Controls)
                ProtectGrids(child, permission);
        }

        private void CheckAuthorization()
        {
            if (endingSession) return;
            try
            {
                if (!session.AuthorizationChanged()) return;
                CloseOpenDialogs();
                Navigate("dashboard");
                notice.Text = "Your permissions changed. The workspace was refreshed.";
            }
            catch (BusinessException failure)
            {
                EndSession(failure is SessionExpiredException ? failure.Message :
                    "DVLD could not verify your session. Sign in again when the database is available.");
            }
        }

        private void CloseOpenDialogs()
        {
            foreach (Form form in Application.OpenForms.Cast<Form>().Reverse().Where(form => form != this).ToArray())
            {
                form.DialogResult = DialogResult.Cancel;
                form.Close();
            }
        }

        internal void EndSession(string message)
        {
            if (endingSession) return;
            endingSession = true;
            sessionMonitor.Stop();
            CloseOpenDialogs();
            try { session.SignOut(); }
            catch (BusinessException) { /* SignOut always clears its local state. */ }
            SignedOut = true;
            EditDialog.ShowMessage(this, "Session ended", message);
            Close();
        }

        private void UpdateNavigation()
        {
            foreach (var destination in destinations)
                destination.Value.Button.Enabled = CanNavigate(destination.Key);
        }

        private void UpdateOffice() => office.Text = $"{session.Settings.OfficeName}\n{session.CurrentUser.Username}  ·  {session.CurrentUser.Role}";

        private bool Confirm(string message)
        {
            using var dialog = new EditDialog("Confirm action", message, "&Confirm", 225, 520, preferCancel: true);
            return dialog.ShowDialog(this) == DialogResult.OK;
        }

        private void Success(string message)
        {
            notice.Text = message;
            if (session.Settings.ShowSuccessDialogs)
                EditDialog.ShowMessage(this, "DVLD", message);
        }

        private void Run(Action action, string success, Action refresh = null)
        {
            try
            {
                action();
                session.Reload();
                refresh?.Invoke();
                Success(success);
            }
            catch (SessionExpiredException failure)
            {
                EndSession(failure.Message);
            }
            catch (BusinessException failure)
            {
                ShowFailure(failure.Message);
            }
        }

        private void ShowFailure(string message)
        {
            notice.Text = message;
            EditDialog.ShowMessage(this, "Action unavailable", message);
        }

        private bool Save(EditDialog dialog, string success, Action refresh = null)
        {
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return false;
            session.Reload();
            refresh?.Invoke();
            Success(success);
            return true;
        }

        private static string Day(DateTime time) => time.ToString("dd MMM yyyy");
        private static string Stamp(DateTime time) => time.ToString("dd MMM yyyy HH:mm");
        private string Fee(decimal amount, string currency) => session.Money(amount, currency);
        private string Fee(ServiceType offer) => Fee(offer.Fee, offer.Currency);
    }
}
