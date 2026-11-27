using System;
using System.Drawing;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation.Features.Accounts
{
    internal sealed class LoginForm : Form
    {
        public LoginForm(WorkspaceService session)
        {
            Text = "DVLD | Sign in";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(750, 500);
            MinimumSize = new Size(640, 460);
            MaximizeBox = false;
            Font = Theme.BodyFont;
            BackColor = Theme.Surface;
            ForeColor = Theme.Ink;
            var root = Theme.Table(2);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 39));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 61));

            var brand = Theme.Table();
            brand.BackColor = Theme.Navy;
            brand.Padding = new Padding(24, 44, 24, 28);
            brand.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            brand.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            brand.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var brandName = Theme.Label("DVLD", Theme.HeadingFont, Color.White);
            brand.Controls.Add(brandName, 0, 0);
            var caption = Theme.Label("Driving License\nManagement System", Theme.SubheadingFont, Theme.SidebarText);
            caption.Margin = new Padding(0, 12, 0, 0);
            brand.Controls.Add(caption, 0, 1);
            brand.Controls.Add(Theme.Label("Licensing workspace", Theme.SmallFont, Theme.SidebarText), 0, 2);
            root.Controls.Add(brand, 0, 0);

            var fields = Theme.Table();
            fields.Padding = new Padding(34, 40, 34, 18);
            var heading = Theme.Label("Sign in", Theme.HeadingFont);
            fields.Controls.Add(heading, 0, 0);
            var hint = Theme.Label("Enter your DVLD account credentials.", Theme.BodyFont, Theme.Muted);
            hint.Margin = new Padding(0, 5, 0, 22);
            fields.Controls.Add(hint, 0, 1);
            var user = AddEntry(fields, 2, "&Username", false);
            var password = AddEntry(fields, 4, "&Password", true);
            var remember = new CheckBox { Text = "Remember me (unavailable)", Enabled = false, AutoSize = true, Margin = new Padding(0, 5, 0, 12) };
            fields.Controls.Add(remember, 0, 6);
            var signIn = Theme.Button("&Sign in", true);
            signIn.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            fields.Controls.Add(signIn, 0, 7);
            var error = new ValidationLabel();
            fields.Controls.Add(error, 0, 8);
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            for (int index = 1; index <= 8; index++)
                fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(fields, 1, 0);
            Controls.Add(root);
            Load += (_, _) => Theme.FitToWorkingArea(this);
            AcceptButton = signIn;
            signIn.Click += (_, _) =>
            {
                try
                {
                    session.SignIn(user.Text, password.Text);
                    password.Clear();
                    DialogResult = DialogResult.OK;
                }
                catch (BusinessException failure)
                {
                    error.ShowError(failure.Message);
                    password.Clear();
                    password.Focus();
                }
            };
        }

        private static TextBox AddEntry(TableLayoutPanel layout, int row, string label, bool masked)
        {
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 0, 0, 4) }, 0, row);
            var field = new TextBox
            {
                Dock = DockStyle.Top,
                AccessibleName = label.Replace("&", ""),
                UseSystemPasswordChar = masked,
                MaxLength = masked ? 128 : 80,
                Margin = new Padding(0, 0, 0, 11)
            };
            layout.Controls.Add(field, 0, row + 1);
            return field;
        }
    }
}
