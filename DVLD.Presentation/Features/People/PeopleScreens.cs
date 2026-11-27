using System;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildPeople()
        {
            var page = new GridPage<Person>(() => session.People.OrderBy(item => item.Name),
                [
                    new("ID", item => item.Id, 53), new("Name", item => item.Name, 135),
                    new("National number", item => item.NationalNumber, 115), new("Birth date", item => Day(item.BirthDate), 95),
                    new("Phone", item => item.Phone, 75), new("Email", item => item.Email, 150)
                ], item => $"{item.Id} {item.Name} {item.NationalNumber} {item.Phone} {item.Email}", "Search people by name, number or contact",
                item => item.HasPhoto ? "With photo" : "Without photo", ["With photo", "Without photo"],pagedSource:session.BrowsePeople);
            page.AddAction("Add person", () => EditPerson(null, page.RefreshRecords), true);
            page.AddRowAction("View details", ShowPerson, true);
            page.AddRowAction("Edit person", person => EditPerson(person, page.RefreshRecords));
            page.AddRowAction("Delete person", person =>
            {
                if (Confirm($"Delete {person.Name}?"))
                    Run(() => session.DeletePerson(person), "Person deleted.", page.RefreshRecords);
            });
            return page;
        }

        private void ShowPerson(Person person)
        {
            using var dialog = new EditDialog("Person details", "", null, 465);
            var card = new PersonCard();
            card.ShowPerson(session.WithPhoto(person));
            dialog.AddContent(card);
            dialog.AddFacts(("Person ID", person.Id.ToString()), ("Birth date", Day(person.BirthDate)),
                ("Phone", person.Phone), ("Email", person.Email), ("Address", person.Address),
                ("Nationality", session.Countries.FirstOrDefault(item => item.Code == person.Country)?.Name));
            dialog.ShowDialog(this);
        }

        private void EditPerson(Person person, Action refresh)
        {
            using var dialog = new EditDialog(person == null ? "Add person" : "Edit person",
                "Full name, national number, and birth date are required.", height: 462, width: 825);
            var page = Theme.Table(2);
            page.AutoSize = true;
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));

            var fields = Theme.Table(2);
            fields.AutoSize = true;
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            var name = new TextBox { Text = person?.Name ?? "", MaxLength = 160 };
            var number = new TextBox { Text = person?.NationalNumber ?? "", MaxLength = 32 };
            var birth = new BirthDateInput(person?.BirthDate);
            var nationality = new NationalityInput(session.Countries, person == null ? "JO" : person.Country);
            var phone = new TextBox { Text = person?.Phone ?? "", MaxLength = 40 };
            var email = new TextBox { Text = person?.Email ?? "", MaxLength = 254 };
            var address = new TextBox { Text = person?.Address ?? "", MaxLength = 500, Multiline = true, Height = 52, ScrollBars = ScrollBars.Vertical };

            EditDialog.AddAlignedField(fields, "&Full name", name, 0, 0);
            EditDialog.AddAlignedField(fields, "&National number", number, 1, 0);
            EditDialog.AddAlignedField(fields, "&Birth date (dd/MM/yyyy)", birth, 0, 2);
            EditDialog.AddAlignedField(fields, "Nationalit&y", nationality, 1, 2);
            EditDialog.AddAlignedField(fields, "&Phone", phone, 0, 4);
            EditDialog.AddAlignedField(fields, "&Email", email, 1, 4);
            EditDialog.AddAlignedField(fields, "&Address", address, 0, 6);
            fields.SetColumnSpan(address, 2);
            page.Controls.Add(fields, 0, 0);

            var photo = new ProfilePhotoEditor(session.WithPhoto(person)?.Photo) { Dock = DockStyle.Top };
            photo.SetInitials(name.Text);
            name.TextChanged += (_, _) => photo.SetInitials(name.Text);
            birth.DateTextChanged += (_, _) => dialog.ClearValidation();
            foreach (var editor in new Control[] { name, number, nationality, phone, email, address })
                editor.TextChanged += (_, _) => dialog.ClearValidation();
            page.Controls.Add(photo, 1, 0);
            dialog.AddContent(page);
            dialog.SaveChanges = () => session.SavePerson(new Person
            {
                Id = person?.Id ?? 0,
                Name = EditDialog.Required(name, "a full name"),
                NationalNumber = EditDialog.Required(number, "a national number"),
                BirthDate = birth.ReadDate(),
                Country = nationality.ReadCode(),
                Phone = phone.Text,
                Email = email.Text,
                Address = address.Text,
                Photo = photo.Photo
            });
            Save(dialog, person == null ? "Person added." : "Person updated.", refresh);
        }
    }
}
