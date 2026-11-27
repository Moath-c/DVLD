using System;
using System.Drawing;
using System.IO;
using System.Security;
using System.Windows.Forms;

namespace DVLD.Presentation.Controls
{
    internal static class Theme
    {
        private static string PreferenceFile => Environment.GetEnvironmentVariable("DVLD_THEME_FILE") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DVLD","theme.txt");
        public static bool Dark { get; private set; }

        public static void LoadPreference()
        {
            try { Dark=File.Exists(PreferenceFile) && File.ReadAllText(PreferenceFile).Trim()=="Dark"; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { Dark=false; }
        }

        public static void SavePreference(bool dark)
        {
            string destination=PreferenceFile;
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.WriteAllText(destination,dark?"Dark":"Light");
            Dark=dark;
        }

        public static Color Navy => Dark ? Color.FromArgb(13,20,33) : Color.FromArgb(17,29,50);
        public static readonly Color NavySelected = Color.FromArgb(36, 62, 100);
        public static readonly Color SidebarText = Color.FromArgb(220, 230, 246);
        public static Color Accent => Dark ? Color.FromArgb(135,181,255) : Color.FromArgb(29,78,188);
        public static Color OnAccent => Dark ? Color.FromArgb(13,29,53) : Color.White;
        public static Color Canvas => Dark ? Color.FromArgb(19,27,42) : Color.FromArgb(242,246,251);
        public static Color Surface => Dark ? Color.FromArgb(30,42,63) : Color.White;
        public static Color Ink => Dark ? Color.FromArgb(236,243,255) : Color.FromArgb(22,38,63);
        public static Color Muted => Dark ? Color.FromArgb(175,192,218) : Color.FromArgb(77,96,121);
        public static Color Line => Dark ? Color.FromArgb(66,83,112) : Color.FromArgb(218,228,240);
        public static Color Header => Dark ? Color.FromArgb(39,54,79) : Color.FromArgb(229,237,248);
        public static Color Selection => Dark ? Color.FromArgb(57,83,125) : Color.FromArgb(212,228,255);
        public static Color Alternate => Dark ? Color.FromArgb(34,47,70) : Color.FromArgb(248,250,253);
        public static Color Error => Dark ? Color.FromArgb(255,166,159) : Color.DarkRed;

        public static Font Font(float points, FontStyle style = FontStyle.Regular) => new Font("Segoe UI", points, style);
        public static Font BodyFont { get; } = Font(10);
        public static Font HeadingFont { get; } = Font(25, FontStyle.Bold);
        public static Font CompactHeadingFont { get; } = Font(19, FontStyle.Bold);
        public static Font SubheadingFont { get; } = Font(13, FontStyle.Bold);
        public static Font SmallFont { get; } = Font(9);
        public static Font BoldFont { get; } = Font(10, FontStyle.Bold);
        public static Font NavigationFont { get; } = Font(9, FontStyle.Bold);

        public static Label Label(string text, Font font = null, Color? color = null) => new Label
        {
            Text = text, Font = font ?? BodyFont, ForeColor = color ?? Ink,
            AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 4)
        };

        public static Button Button(string text, bool primary = false) => new ActionButton
        {
            Text = text, AutoSize = true, MinimumSize = new Size(0, 34), Padding = new Padding(10, 0, 10, 0),
            FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Font = BoldFont,
            BackColor = primary ? Accent : Surface, ForeColor = primary ? OnAccent : Accent,
            FlatAppearance = { BorderColor = primary ? Accent : Line },
            Margin = new Padding(0, 0, 8, 6)
        };

        public static FlowLayoutPanel Flow(FlowDirection direction = FlowDirection.LeftToRight) => new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = direction,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty
        };

        public static TableLayoutPanel Table(int columns = 1) => new TableLayoutPanel
        {
            ColumnCount = columns, Dock = DockStyle.Fill, Margin = Padding.Empty
        };

        public static void FitToWorkingArea(Form form)
        {
            ApplyNativeInputs(form);
            var area = Screen.FromControl(form).WorkingArea;
            var size = new Size(Math.Min(form.Width, area.Width), Math.Min(form.Height, area.Height));
            int left = Math.Max(area.Left, Math.Min(form.Left, area.Right - size.Width));
            int top = Math.Max(area.Top, Math.Min(form.Top, area.Bottom - size.Height));
            form.Bounds = new Rectangle(new Point(left, top), size);
        }

        public static void ApplyNativeInputs(Control view)
        {
            if (view is TextBoxBase or ComboBox or ListControl or UpDownBase)
            {
                view.BackColor=Surface;
                view.ForeColor=Ink;
            }
            if (Dark && view is ComboBox { DropDownStyle: ComboBoxStyle.DropDownList, DrawMode: DrawMode.Normal } choice)
            {
                choice.DrawMode=DrawMode.OwnerDrawFixed;
                choice.DrawItem+=(_,args)=>
                {
                    bool selected=(args.State&DrawItemState.Selected)!=0;
                    using var background=new SolidBrush(selected?Selection:Surface);
                    args.Graphics.FillRectangle(background,args.Bounds);
                    var item=args.Index>=0?choice.GetItemText(choice.Items[args.Index]):"";
                    var textBounds=args.Bounds;
                    textBounds.Inflate(-2,0);
                    TextRenderer.DrawText(args.Graphics,item,choice.Font,textBounds,choice.Enabled?Ink:Muted,
                        TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding);
                    args.DrawFocusRectangle();
                };
            }
            foreach (Control child in view.Controls)
                ApplyNativeInputs(child);
        }

        private sealed class ActionButton : Button
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                if (Enabled || !Dark)
                {
                    base.OnPaint(e);
                    return;
                }
                using var fill=new SolidBrush(Surface);
                using var border=new Pen(Line);
                e.Graphics.FillRectangle(fill,ClientRectangle);
                e.Graphics.DrawRectangle(border,0,0,Width-1,Height-1);
                var format=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
                if (!ShowKeyboardCues) format|=TextFormatFlags.HidePrefix;
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Muted,format);
            }
        }

        public static (Color Background, Color Text) Status(string status) => status switch
        {
            "Active" or "Active license" or "Completed" or "Passed" or "Released" => (Color.FromArgb(224, 246, 235), Color.FromArgb(19, 98, 59)),
            "Pending" or "Scheduled" => (Color.FromArgb(226, 238, 255), Color.FromArgb(24, 69, 150)),
            "Detained" or "Failed" or "Expired" => (Color.FromArgb(255, 235, 220), Color.FromArgb(133, 52, 16)),
            _ => (Alternate, Ink)
        };
    }
}
