using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DVLD.Business;

namespace DVLD.Presentation.Controls
{
    internal sealed class ProfilePortrait : UserControl
    {
        private readonly PictureBox photo;
        private readonly Label initials;

        public ProfilePortrait()
        {
            BackColor = Theme.Header;
            initials = Theme.Label("—", Theme.SubheadingFont, Theme.Accent);
            initials.Dock = DockStyle.Fill;
            initials.AutoSize = false;
            initials.TextAlign = ContentAlignment.MiddleCenter;
            photo = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "Profile photo" };
            Controls.Add(photo);
            Controls.Add(initials);
            photo.Visible = false;
        }

        public void SetInitials(string name) => initials.Text = string.IsNullOrWhiteSpace(name)
            ? "—"
            : string.Concat(name.Split([' '], StringSplitOptions.RemoveEmptyEntries).Take(2).Select(part => char.ToUpperInvariant(part[0])));

        public void SetImage(Image image)
        {
            var previous = photo.Image;
            photo.Image = image;
            photo.Visible = image != null;
            initials.Visible = image == null;
            if (image != null) photo.BringToFront();
            previous?.Dispose();
        }

        public void ShowStoredPhoto(byte[] bytes)
        {
            try { SetImage(ProfileImages.Open(bytes)); }
            catch (BusinessException) { SetImage(null); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && photo != null)
            {
                photo.Image?.Dispose();
                photo.Image = null;
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class PersonCard : UserControl
    {
        private readonly ProfilePortrait portrait;
        private readonly Label name;
        private readonly Label national;
        private readonly Label contact;
        private byte[] displayedPhoto;

        public PersonCard()
        {
            Height = 106;
            BackColor = Theme.Surface;
            Margin = new Padding(0, 6, 0, 8);
            Padding = new Padding(12);
            var layout = Theme.Table(2);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            portrait = new ProfilePortrait { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0) };
            layout.Controls.Add(portrait, 0, 0);

            var text = Theme.Table();
            name = AddLine(text, 0, Theme.SubheadingFont, Theme.Ink);
            national = AddLine(text, 1, Theme.BodyFont, Theme.Muted);
            contact = AddLine(text, 2, Theme.SmallFont, Theme.Muted);
            text.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(text, 1, 0);
            Controls.Add(layout);
            ShowPerson(null);
        }

        private static Label AddLine(TableLayoutPanel table, int row, Font font, Color color)
        {
            var label = Theme.Label("", font, color);
            label.Dock = DockStyle.Top;
            label.AutoEllipsis = true;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(label, 0, row);
            return label;
        }

        public void ShowPerson(Person person)
        {
            if (!ReferenceEquals(displayedPhoto, person?.Photo))
            {
                portrait.ShowStoredPhoto(person?.Photo);
                displayedPhoto = person?.Photo;
            }
            portrait.SetInitials(person?.Name);
            name.Text = person == null ? "No person selected" : string.IsNullOrWhiteSpace(person.Name) ? "Profile preview" : person.Name;
            national.Text = string.IsNullOrWhiteSpace(person?.NationalNumber) ? "" : $"National number {person.NationalNumber}";
            contact.Text = person == null ? "" : string.Join("  ·  ", new[] { person.Phone, person.Email }.Where(item => !string.IsNullOrEmpty(item)));
        }

    }

    internal sealed class PersonSearchControl : UserControl
    {
        private readonly TextBox input;
        private readonly ListBox results;
        private readonly PersonCard preview;
        private readonly Label summary;
        private readonly Person[] people;
        public Person SelectedPerson => results.SelectedItem as Person;

        public PersonSearchControl(IEnumerable<Person> people, int selectedId = 0, Func<Person, Person> loadPhoto = null)
        {
            this.people = people.OrderBy(person => person.Name).ToArray();
            Font = Theme.BodyFont;
            Height = 264;
            AccessibleName = "Person search";
            var layout = Theme.Table();
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = "Find &person by name or national number", AutoSize = true, Margin = new Padding(0, 4, 0, 4) }, 0, 0);
            input = new TextBox { Dock = DockStyle.Top, AccessibleName = "Find person", Margin = new Padding(0, 0, 0, 4) };
            layout.Controls.Add(input, 0, 1);
            results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Matching people", IntegralHeight = false, DisplayMember = nameof(Person.Name), Margin = Padding.Empty };
            results.FormattingEnabled = true;
            results.Format += (_, args) =>
            {
                if (args.ListItem is Person person)
                    args.Value = $"{person.Name}  ·  {person.NationalNumber}";
            };
            layout.Controls.Add(results, 0, 2);
            summary = Theme.Label("", Theme.SmallFont, Theme.Muted);
            layout.Controls.Add(summary, 0, 3);
            preview = new PersonCard { Dock = DockStyle.Top };
            layout.Controls.Add(preview, 0, 4);
            Controls.Add(layout);
            results.SelectedIndexChanged += (_, _) => preview.ShowPerson(loadPhoto == null ? SelectedPerson : loadPhoto(SelectedPerson));
            input.TextChanged += (_, _) => Filter(SelectedPerson?.Id ?? 0);
            Filter(selectedId);
        }

        private void Filter(int selectedId)
        {
            string query = input.Text.Trim();
            var matches = people.Where(person => $"{person.Name} {person.NationalNumber}".IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            results.BeginUpdate();
            results.Items.Clear();
            results.Items.AddRange(matches);
            results.SelectedItem = matches.FirstOrDefault(person => person.Id == selectedId);
            results.EndUpdate();
            summary.Text = matches.Length == 0 ? "No matching people." : $"{matches.Length} available";
        }

        public Person RequireSelection()
        {
            if (SelectedPerson != null)
                return SelectedPerson;
            results.Focus();
            throw new BusinessException("Select a person from the search results.");
        }
    }
}
