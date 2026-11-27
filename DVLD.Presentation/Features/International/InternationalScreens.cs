using System;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildInternational()
        {
            var page = new GridPage<InternationalLicense>(() => session.InternationalLicenses.OrderByDescending(item => item.Id),
                InternationalColumns(true), item => $"{item.Id} {item.LocalLicenseId} {session.Holder(session.License(item.LocalLicenseId)).Name} {session.Holder(session.License(item.LocalLicenseId)).NationalNumber}",
                "Search by international ID, local license ID, name or national number", item => item.Status, ["Active", "Expired", "Superseded"]);
            page.AddAction("New international application", () => IssueInternational(page.RefreshRecords), true);
            page.AddRowAction("View details", item => ShowInternationalLicense(item, this), true);
            page.AddRowAction("Driver history", item => ShowInternationalHistory(session.Driver(item.DriverId)));
            return page;
        }

        private GridColumn<InternationalLicense>[] InternationalColumns(bool showHolder)
        {
            GridColumn<InternationalLicense>[] facts =
            [
                new("Local ID", item => item.LocalLicenseId, 75), new("Application ID", item => item.ApplicationId, 95),
                new("Issued", item => Day(item.Issued), 95), new("Expires", item => Day(item.Expires), 95), new("Status", item => item.Status, 85, true)
            ];
            return showHolder
                ? [new("License ID", item => item.Id, 90), new("Holder", item => session.Holder(session.License(item.LocalLicenseId)).Name, 138), .. facts]
                : [new("License ID", item => item.Id, 90), .. facts];
        }

        private void IssueInternational(Action refresh)
        {
            var candidates = session.Licenses.Where(item => item.Status == "Active" && item.ClassCode == "ORDINARY_CAR")
                .OrderBy(item => session.Holder(item).Name).Select(LocalChoice).ToArray();
            if (candidates.Length == 0)
            {
                ShowFailure("No active local licenses are available for an international application.");
                return;
            }
            using var dialog = new EditDialog("International license application",
                $"Application fee: {Fee(session.PreviewFee(WorkspaceService.International))} · Validity: Up to {session.Settings.InternationalYears} year(s)",
                "&Create and issue", 450);
            var local = dialog.Choice("Active &local license", candidates, nameof(ChoiceItem<LocalLicense>.Display));
            var notes = dialog.TextField("&Notes", multiline: true);
            var replace = new CheckBox { Text = "Replace the active international license for this driver", AutoSize = true };
            dialog.AddContent(replace);
            void UpdateReplacement()
            {
                var selected = (ChoiceItem<LocalLicense>)local.SelectedItem;
                replace.Checked = false;
                replace.Enabled = session.InternationalLicenses.Any(item => item.DriverId == selected.Value.DriverId && item.Status == "Active");
            }
            local.SelectedIndexChanged += (_, _) => UpdateReplacement();
            UpdateReplacement();
            InternationalLicense issued = null;
            dialog.SaveChanges = () => issued = session.IssueInternational(EditDialog.Select<ChoiceItem<LocalLicense>>(local, "a local license").Value, notes.Text.Trim(), replace.Checked);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                session.Reload();
                refresh();
                Success($"International license #{issued.Id} issued.");
            }
        }

        private void ShowInternationalLicense(InternationalLicense item, IWin32Window owner)
        {
            using var dialog = new EditDialog("International license details", "", null, 585);
            var card = new PersonCard();
            card.ShowPerson(session.WithPhoto(session.Holder(session.License(item.LocalLicenseId))));
            dialog.AddContent(card);
            dialog.AddFacts(("International ID", item.Id.ToString()), ("Local license ID", item.LocalLicenseId.ToString()), ("Driver ID", item.DriverId.ToString()),
                ("Application ID", item.ApplicationId.ToString()), ("Status", item.Status), ("Issued", Day(item.Issued)), ("Expires", Day(item.Expires)),
                ("Previous international license", item.PreviousId?.ToString()));
            dialog.ShowDialog(owner);
        }
    }
}
