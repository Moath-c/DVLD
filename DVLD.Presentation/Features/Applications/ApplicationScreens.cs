using System;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildApplications()
        {
            var page = new GridPage<LicenseApplication>(() => session.Applications.OrderByDescending(item => item.Id),
                [
                    new("ID", item => item.Id, 57), new("Applicant", item => item.ApplicantName, 125),
                    new("Type", item => item.Type, 185), new("Class", item => session.Class(item.ClassCode).Name, 110),
                    new("Created", item => Day(item.Created), 105), new("Status", item => item.Status.ToString(), 90, true)
                ], item => $"{item.Id} {session.Person(item.PersonId).Name} {session.Person(item.PersonId).NationalNumber} {item.Type} {item.ClassCode}",
                "Search by application ID, applicant, national number or type", item => item.Status.ToString(), ["Pending", "Completed", "Cancelled"],
                pagedSource:session.BrowseApplications,descending:true);
            page.AddAction("New local application", () => CreateLocalApplication(page.RefreshRecords), true);
            page.AddAction("Application types and fees", () => ConfigureFees("Application types and fees", "Applications", session.ApplicationTypes));
            page.AddRowAction("View details", ShowApplication, true);
            page.AddRowAction("Test progress", ShowTestProgress);
            page.AddRowAction("Cancel application", item =>
            {
                if (Confirm($"Cancel application #{item.Id}? Scheduled tests under this application will close."))
                    Run(() => session.CancelApplication(item), "Application cancelled.", page.RefreshRecords);
            });
            return page;
        }

        private void CreateLocalApplication(Action refresh)
        {
            using var dialog = new EditDialog("New local application", $"First-time application fee: {Fee(session.PreviewFee(WorkspaceService.FirstTime))}.", "&Create application", 650);
            var picker = new PersonSearchControl(session.People, loadPhoto: session.WithPhoto);
            dialog.AddContent(picker);
            var classes = dialog.Choice("&License class", session.Classes.Where(item => item.Active), nameof(LicenseClass.Display));
            var notes = dialog.TextField("&Notes", multiline: true);
            LicenseApplication created = null;
            dialog.SaveChanges = () => created = session.CreateLocalApplication(picker.RequireSelection().Id,
                EditDialog.Select<LicenseClass>(classes, "a license class"), notes.Text.Trim());

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                session.Reload();
                refresh();
                Success($"Application #{created.Id} created. Schedule the vision test in Tests.");
            }
        }

        private void ShowApplication(LicenseApplication application)
        {
            using var dialog = new EditDialog("Application details", "", null, 545);
            var card = new PersonCard();
            card.ShowPerson(session.WithPhoto(session.Person(application.PersonId)));
            dialog.AddContent(card);
            dialog.AddFacts(("Application ID", application.Id.ToString()), ("Type", application.Type), ("Class", session.Class(application.ClassCode).Display),
                ("Status", application.Status.ToString()), ("Created", Stamp(application.Created)), ("Application fee", Fee(application.Fee, application.Currency)), ("Notes", application.Notes));
            var history = session.ApplicationHistory(application.Id);
            dialog.AddFacts(("Status history", string.Join(Environment.NewLine, history.Select(item => $"{Stamp(item.Time)} · {item.State} · {item.Actor}"))));
            dialog.ShowDialog(this);
        }

        private void ConfigureFees(string title, string area, System.Collections.Generic.IReadOnlyList<ServiceType> fees)
        {
            bool tests = area == "Tests";
            bool editable = session.Can(WorkspaceService.ManageSettings);
            using var dialog = new EditDialog(title, "Fee changes apply to future records.", editable ? "&Save" : null);
            var inputs = fees.Select(item =>
            {
                var amount = dialog.Number(item.Name, item.Fee, 999999999.999m, decimals: 3);
                var currency = dialog.Choice("Currency", session.Currencies, current: item.Currency);
                amount.Enabled = currency.Enabled = editable;
                var active = new CheckBox { Text = "Service active", Checked = item.Active, AutoSize = true, Enabled = editable };
                if (!tests) dialog.AddContent(active);
                return (Item: item, Amount: amount, Currency: currency, Active: active);
            }).ToArray();
            dialog.SaveChanges = () =>
            {
                var changed = inputs.Where(x => x.Amount.Value != x.Item.Fee || (string)x.Currency.SelectedItem != x.Item.Currency || x.Active.Checked != x.Item.Active)
                    .Select(x => new ServiceType(x.Item.Code, x.Item.Name, x.Amount.Value, (string)x.Currency.SelectedItem) { Active = x.Active.Checked });
                session.SaveFees(tests, changed);
            };
            Save(dialog, "Fees updated.");
        }
    }
}
