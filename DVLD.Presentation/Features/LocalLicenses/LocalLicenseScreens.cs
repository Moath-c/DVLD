using System;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildLocalLicenses()
        {
            var page = new GridPage<LocalLicense>(() => session.Licenses.OrderByDescending(item => item.Id),
                LocalColumns(true), item => $"{item.Id} {session.Holder(item).Name} {session.Holder(item).NationalNumber} {item.ClassCode}",
                "Search by license ID, national number or holder", item => item.Status, ["Active", "Expired", "Detained", "Superseded"]);
            page.AddAction("Issue first-time license", () => IssueFirstLicense(page.RefreshRecords), true);
            page.AddAction("License classes", ConfigureClasses);
            page.AddRowAction("View license", item => ShowLocalLicense(item, this), true);
            page.AddRowAction("Renew", item => RenewLicense(item, page.RefreshRecords));
            page.AddRowAction("Replace lost", item => ProcessLocalService(item, LocalService.LostReplacement, page.RefreshRecords));
            page.AddRowAction("Replace damaged", item => ProcessLocalService(item, LocalService.DamagedReplacement, page.RefreshRecords));
            page.AddRowAction("License history", item => ShowLocalHistory(session.Driver(item.DriverId)));
            return page;
        }

        private GridColumn<LocalLicense>[] LocalColumns(bool showHolder)
        {
            GridColumn<LocalLicense>[] facts =
            [
                new("Class", item => session.Class(item.ClassCode).Name, 100), new("Issued", item => Day(item.Issued), 98),
                new("Expires", item => Day(item.Expires), 98), new("Status", item => item.Status, 90, true),
                new("Issue reason", item => item.Reason, 135)
            ];
            return showHolder
                ? [new("License ID", item => item.Id, 75), new("Holder", item => session.Holder(item).Name, 122),
                    new("National number", item => session.Holder(item).NationalNumber, 112), ..facts]
                : [new("License ID", item => item.Id, 82), .. facts];
        }

        private void ShowLocalLicense(LocalLicense item, IWin32Window owner)
        {
            using var dialog = new EditDialog("Local license details", "", null, 665);
            var card = new PersonCard();
            card.ShowPerson(session.WithPhoto(session.Holder(item)));
            dialog.AddContent(card);
            dialog.AddFacts(("License ID", item.Id.ToString()), ("Driver ID", item.DriverId.ToString()),
                ("Application ID", item.ApplicationId.ToString()), ("License class", session.Class(item.ClassCode).Display),
                ("Status", item.Status), ("Issued", Day(item.Issued)), ("Expires", Day(item.Expires)), ("Issue reason", item.Reason),
                ("Application fee", Fee(session.Application(item.ApplicationId).Fee, session.Application(item.ApplicationId).Currency)),
                ("Issuance fee", Fee(item.IssuanceFee, item.Currency)),
                ("Previous license", item.PreviousLicenseId?.ToString()));
            dialog.ShowDialog(owner);
        }

        private void IssueFirstLicense(Action refresh)
        {
            var eligible = session.Applications.Where(item => item.TypeCode == WorkspaceService.FirstTime && session.CanIssue(item)).OrderByDescending(item => item.Id).Select(ApplicationChoice).ToArray();
            if (eligible.Length == 0)
            {
                ShowFailure("No applications are ready to issue. Record a pass for vision, written and practical tests first.");
                return;
            }

            using var dialog = new EditDialog("Issue first-time license", "Choose an application with all three tests passed.", "&Issue license", 390);
            var choice = dialog.Choice("&Application", eligible, nameof(ChoiceItem<LicenseApplication>.Display));
            var facts = Theme.Label("");
            dialog.AddContent(facts);
            void UpdateSummary()
            {
                var application = ((ChoiceItem<LicenseApplication>)choice.SelectedItem).Value;
                var licenseClass = session.Class(application.ClassCode);
                facts.Text = $"{licenseClass.Display}\nValidity: {licenseClass.Years} year(s)\nIssuance fee: {Fee(licenseClass.Fee, licenseClass.Currency)}";
            }
            choice.SelectedIndexChanged += (_, _) => UpdateSummary();
            UpdateSummary();
            LocalLicense issued = null;
            dialog.SaveChanges = () => issued = session.IssueFirstLicense(EditDialog.Select<ChoiceItem<LicenseApplication>>(choice, "an application").Value);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                session.Reload();
                refresh();
                Success($"Local license #{issued.Id} issued.");
            }
        }

        private void ProcessLocalService(LocalLicense license, LocalService service, Action refresh)
        {
            var offer = session.PreviewFee(WorkspaceService.ServiceCode(service));
            using var dialog = new EditDialog(offer.Name, $"Service fee: {Fee(offer)}.", "&Process service", 435);
            dialog.AddFacts(("License ID", license.Id.ToString()), ("Holder", session.Holder(license).Name),
                ("Status", license.Status), ("Expires", Day(license.Expires)));
            var notes = dialog.TextField("&Notes", multiline: true);
            LocalLicense issued = null;
            dialog.SaveChanges = () => issued = session.ProcessLocalService(license, service, notes.Text.Trim());
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                session.Reload();
                refresh();
                Success($"License #{issued.Id} issued. License #{license.Id} moved to history.");
            }
        }

        private void RenewLicense(LocalLicense license, Action refresh)
        {
            var request = session.PendingRenewal(license);
            if (request != null && !session.CanIssue(request))
            {
                ShowFailure($"Renewal application #{request.Id} needs a passed vision test. Open Tests to schedule or record the result.");
                return;
            }
            var offer = session.PreviewFee(WorkspaceService.Renewal);
            string prompt = request == null
                ? $"Application fee: {Fee(offer)}. Schedule and pass a vision test before completing renewal."
                : $"Vision test passed for application #{request.Id}.";
            using var dialog = new EditDialog("Renew license", prompt, request == null ? "&Start renewal" : "&Complete renewal", 400);
            dialog.AddFacts(("License ID", license.Id.ToString()), ("Expires", Day(license.Expires)));
            var notes = request == null ? dialog.TextField("&Notes", multiline: true) : null;
            int result = 0;
            dialog.SaveChanges = () => result = request == null ? session.StartRenewal(license, notes.Text).Id : session.CompleteRenewal(request).Id;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            session.Reload();
            refresh();
            Success(request == null ? $"Renewal application #{result} created. Schedule a vision test in Tests." : $"Renewed license #{result} issued.");
        }

        private void ConfigureClasses()
        {
            bool editable = session.Can(WorkspaceService.ManageSettings);
            using var dialog = new EditDialog("License classes", "Class configuration for future licensing.", editable ? "&Save" : null, height: 560);
            var classes = dialog.Choice("&Class", session.Classes, nameof(LicenseClass.Display));
            var name = dialog.TextField("&Class name");
            var age = dialog.Number("&Minimum age", 18, 100, 16);
            var years = dialog.Number("&Validity (years)", 1, 25, 1);
            var fee = dialog.Number("&Issuance fee", 0, 999999999.999m, decimals: 3);
            var currency = dialog.Choice("&Currency", session.Currencies);
            var active = new CheckBox { Text = "Class active", AutoSize = true };
            dialog.AddContent(active);
            name.Enabled = age.Enabled = years.Enabled = fee.Enabled = currency.Enabled = active.Enabled = editable;
            void Pick()
            {
                var licenseClass = (LicenseClass)classes.SelectedItem;
                name.Text = licenseClass.Name;
                age.Value = licenseClass.MinimumAge;
                years.Value = licenseClass.Years;
                fee.Value = licenseClass.Fee;
                currency.SelectedItem = licenseClass.Currency;
                active.Checked = licenseClass.Active;
            }
            classes.SelectedIndexChanged += (_, _) => Pick();
            Pick();
            dialog.SaveChanges = () => session.SaveLicenseClass((LicenseClass)classes.SelectedItem,
                EditDialog.Required(name, "a class name"), (int)age.Value, (int)years.Value, fee.Value, (string)currency.SelectedItem, active.Checked);
            Save(dialog, "License class updated.");
        }

        private ChoiceItem<LocalLicense> LocalChoice(LocalLicense item)
        {
            var person = session.Holder(item);
            return new ChoiceItem<LocalLicense>(item, $"#{item.Id} · {person.Name} · {person.NationalNumber} · Class {item.ClassCode}");
        }
    }
}
