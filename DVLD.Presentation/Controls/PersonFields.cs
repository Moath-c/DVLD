using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using DVLD.Business;

namespace DVLD.Presentation.Controls
{
    internal sealed class BirthDateInput : UserControl
    {
        private readonly TextBox entry;
        private readonly Button calendarButton;
        private ToolStripDropDown calendarPopup;
        public event EventHandler DateTextChanged;
        private static DateTime Latest => DateTime.UtcNow.Date;
        private static readonly DateTime Earliest = new DateTime(1900, 1, 1);

        public BirthDateInput() : this(null) { }

        public BirthDateInput(DateTime? date)
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            var layout = Theme.Table(2);
            layout.AutoSize = true;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            entry = new TextBox
            {
                AccessibleName = "Birth date", AccessibleDescription = "Enter day, month and year as dd/MM/yyyy.",
                Text = date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "",
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty, MaxLength = 20
            };
            calendarButton = Theme.Button("Calendar");
            calendarButton.AccessibleName = "Birth date calendar";
            calendarButton.Margin = new Padding(6, 0, 0, 0);
            calendarButton.Click += (_, _) => ShowCalendar();
            entry.TextChanged += (_, _) => DateTextChanged?.Invoke(this, EventArgs.Empty);
            entry.KeyDown += (_, args) =>
            {
                if (!args.Alt || args.KeyCode != Keys.Down) return;
                args.SuppressKeyPress = true;
                ShowCalendar();
            };
            layout.Controls.Add(entry, 0, 0);
            layout.Controls.Add(calendarButton, 1, 0);
            Controls.Add(layout);
        }

        private bool TryDate(out DateTime date) => DateTime.TryParseExact(entry.Text.Trim(), "dd/MM/yyyy",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

        public DateTime ReadDate()
        {
            if (TryDate(out DateTime date) && date >= Earliest && date <= Latest) return date;
            entry.Focus();
            entry.SelectAll();
            throw new BusinessException("Enter a valid birth date from 01/01/1900 through today in dd/MM/yyyy format.");
        }

        private void ShowCalendar()
        {
            if (calendarPopup != null) return;
            var calendar = new MonthCalendar { MinDate = Earliest, MaxDate = Latest, MaxSelectionCount = 1, ShowTodayCircle = false };
            if (TryDate(out DateTime current) && current >= Earliest && current <= Latest)
                calendar.SetDate(current);
            var popup = new ToolStripDropDown { Padding = Padding.Empty, AutoClose = true };
            popup.Items.Add(new ToolStripControlHost(calendar) { Margin = Padding.Empty, Padding = Padding.Empty });
            calendar.DateSelected += (_, args) =>
            {
                entry.Text = args.Start.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                popup.Close();
                entry.Focus();
            };
            calendarPopup = popup;
            popup.Closed += (_, _) =>
            {
                calendarPopup = null;
                // The native popup still finishes reparenting after its Closed event.
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(new MethodInvoker(popup.Dispose));
            };
            popup.Show(calendarButton, new Point(0, calendarButton.Height));
            calendar.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) calendarPopup?.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class NationalityInput : ComboBox
    {
        private readonly CountryOption[] countries;

        public NationalityInput() : this([], null) { }

        public NationalityInput(IEnumerable<CountryOption> options, string current)
        {
            AccessibleName = "Nationality";
            AccessibleDescription = "Search by English name or enter a two-letter ISO country code.";
            DropDownStyle = ComboBoxStyle.DropDown;
            AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            AutoCompleteSource = AutoCompleteSource.ListItems;
            DisplayMember = nameof(CountryOption.Name);
            IntegralHeight = false;
            MaxDropDownItems = 12;
            countries = new[] { new CountryOption(null, "Not specified") }.Concat(options).ToArray();
            Items.AddRange(countries);
            SelectedItem = countries.FirstOrDefault(country => country.Code == current);
        }

        public string ReadCode()
        {
            string input = Text.Trim();
            var match = countries.FirstOrDefault(country =>
                string.Equals(country.Code, input, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(country.Name, input, StringComparison.OrdinalIgnoreCase));
            if (match != null) return match.Code;
            Focus();
            SelectAll();
            throw new BusinessException("Choose a nationality by name or enter its two-letter ISO code.");
        }
    }

    internal sealed class ProfilePhotoEditor : UserControl
    {
        private readonly ProfilePortrait preview;
        private readonly Button remove;
        public byte[] Photo { get; private set; }

        public ProfilePhotoEditor() : this(null) { }

        public ProfilePhotoEditor(byte[] existing)
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);
            BackColor = Theme.Surface;
            AccessibleName = "Profile photo editor";
            var layout = Theme.Table();
            layout.AutoSize = true;
            layout.Controls.Add(Theme.Label("Profile photo", Theme.SubheadingFont), 0, 0);
            preview = new ProfilePortrait { Height = 96, Dock = DockStyle.Top, Margin = new Padding(0, 5, 0, 9) };
            layout.Controls.Add(preview, 0, 1);
            var buttons = Theme.Table();
            buttons.AutoSize = true;
            buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var choose = Theme.Button("Choose &photo");
            choose.Click += (_, _) => ChoosePhoto();
            remove = Theme.Button("&Remove photo");
            remove.Click += (_, _) => SetPhoto(null);
            choose.Dock = remove.Dock = DockStyle.Top;
            choose.Margin = new Padding(0, 0, 0, 6);
            remove.Margin = Padding.Empty;
            buttons.Controls.Add(choose, 0, 0);
            buttons.Controls.Add(remove, 0, 1);
            layout.Controls.Add(buttons, 0, 2);
            Controls.Add(layout);
            Photo = existing;
            if (existing != null) preview.ShowStoredPhoto(existing);
            remove.Enabled = existing != null;
        }

        public void SetInitials(string name) => preview.SetInitials(name);

        public void LoadFile(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var reader = new BinaryReader(stream);
                if (stream.Length > ProfileImages.MaximumBytes)
                    throw new BusinessException("Choose an image no larger than 5 MiB.");
                SetPhoto(reader.ReadBytes(ProfileImages.MaximumBytes + 1));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new BusinessException("Choose a readable image file.");
            }
        }

        private void SetPhoto(byte[] bytes)
        {
            preview.SetImage(ProfileImages.Open(bytes));
            Photo = bytes;
            remove.Enabled = bytes != null;
        }

        private void ChoosePhoto()
        {
            using var picker = new OpenFileDialog
            {
                Title = "Choose a profile photo", Filter = "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif",
                CheckFileExists = true, Multiselect = false
            };
            var form = FindForm();
            if (picker.ShowDialog(form) != DialogResult.OK) return;
            try { LoadFile(picker.FileName); }
            catch (BusinessException error) { EditDialog.ShowMessage(form, "Photo unavailable", error.Message); }
        }
    }
}
