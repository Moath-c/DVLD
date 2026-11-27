using System;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildDetentions()
        {
            var page = new GridPage<Detention>(() => session.Detentions.OrderByDescending(item => item.Id), DetentionColumns(true),
                item => $"{item.Id} {item.LicenseId} {session.Holder(session.License(item.LicenseId)).Name} {session.Holder(session.License(item.LicenseId)).NationalNumber} {item.Reason}",
                "Search by detention ID, license ID, holder or reason", item => item.Status, ["Detained", "Released"]);
            page.AddAction("Detain license", () => DetainLicense(page.RefreshRecords), true);
            page.AddRowAction("View detention", item => ShowDetention(item, this), true);
            page.AddRowAction("Release license", item => ReleaseLicense(item, page.RefreshRecords));
            page.AddRowAction("Detention and release history", item => ShowDetentionHistory(item.LicenseId));
            return page;
        }

        private GridColumn<Detention>[] DetentionColumns(bool showHolder)
        {
            GridColumn<Detention>[] facts =
            [
                new("Detained", item => Day(item.DetainedOn), 95), new("Released", item => item.ReleasedOn.HasValue ? Day(item.ReleasedOn.Value) : "—", 95),
                new("Fine", item => Fee(item.Fine,item.Currency), 80), new("Status", item => item.Status, 90, true)
            ];
            return showHolder
                ? [new("ID", item => item.Id, 55), new("License ID", item => item.LicenseId, 80),
                    new("Holder", item => session.Holder(session.License(item.LicenseId)).Name, 130), ..facts]
                : [new("ID", item => item.Id, 65), .. facts];
        }

        private void DetainLicense(Action refresh)
        {
            var candidates = session.Licenses.Where(item => item.Status == "Active").OrderBy(item => session.Holder(item).Name).Select(LocalChoice).ToArray();
            if (candidates.Length == 0)
            {
                ShowFailure("There are no active local licenses to detain.");
                return;
            }
            using var dialog = new EditDialog("Detain license", "Select an active local license and enter the reason and fine.", "&Detain license", 440);
            var license = dialog.Choice("&License", candidates, nameof(ChoiceItem<LocalLicense>.Display));
            var reason = dialog.TextField("&Reason", multiline: true);
            var fine = dialog.Number("&Fine", 0, 999999999.999m, decimals: 3);
            var currency = dialog.Choice("&Currency", session.Currencies, current: session.Settings.Currency);
            dialog.SaveChanges = () => session.Detain(EditDialog.Select<ChoiceItem<LocalLicense>>(license, "a license").Value,
                EditDialog.Required(reason, "a detention reason"), fine.Value, (string)currency.SelectedItem);
            Save(dialog, "License detained.", refresh);
        }

        private void ReleaseLicense(Detention item, Action refresh)
        {
            if (item.ReleasedOn.HasValue)
            {
                ShowFailure("This detention has already been released.");
                return;
            }
            using var dialog = new EditDialog("Release detained license", "Review the detention and confirm the release.", "&Release license", 460);
            dialog.AddFacts(("Detention ID", item.Id.ToString()), ("License ID", item.LicenseId.ToString()),
                ("Fine", Fee(item.Fine, item.Currency)), ("Release fee", Fee(session.PreviewFee(WorkspaceService.ReleaseService))), ("Reason", item.Reason));
            var notes = dialog.TextField("&Release notes", multiline: true);
            dialog.SaveChanges = () => session.Release(item, notes.Text.Trim());
            Save(dialog, "License released.", refresh);
        }

        private void ShowDetention(Detention item, IWin32Window owner)
        {
            using var dialog = new EditDialog("Detention details", "", null, 555);
            dialog.AddFacts(("Detention ID", item.Id.ToString()), ("License ID", item.LicenseId.ToString()),
                ("Holder", session.Holder(session.License(item.LicenseId)).Name), ("Status", item.Status), ("Reason", item.Reason), ("Fine", Fee(item.Fine, item.Currency)),
                ("Detained", Stamp(item.DetainedOn)), ("Detained by", item.DetainedBy), ("Released", item.ReleasedOn.HasValue ? Stamp(item.ReleasedOn.Value) : null),
                ("Released by", item.ReleasedBy), ("Release application", item.ReleaseApplicationId?.ToString()));
            dialog.ShowDialog(owner);
        }

        private void ShowDetentionHistory(int licenseId)
        {
            using var dialog = new EditDialog("Detention and release history", $"Local license #{licenseId}", null, 455, 720);
            var history = new RecordGrid<Detention>(DetentionColumns(false), "No detention history.") { Height = 285 };
            history.SetRows(session.Detentions.Where(item => item.LicenseId == licenseId).OrderByDescending(item => item.Id));
            history.RowOpened += (_, _) => ShowDetention(history.Selected, dialog);
            dialog.AddContent(history);
            dialog.ShowDialog(this);
        }
    }
}
