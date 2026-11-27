using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildDrivers()
        {
            string DriverStatus(Driver driver) => session.Licenses.Any(item => item.DriverId == driver.Id && item.Status == "Active")
                ? "Active license" : "No active license";

            var page = new GridPage<Driver>(() => session.Drivers.OrderBy(item => session.Person(item.PersonId).Name),
                [
                    new("Driver ID", item => item.Id, 75), new("Name", item => session.Person(item.PersonId).Name, 155),
                    new("National number", item => session.Person(item.PersonId).NationalNumber, 110),
                    new("Registered", item => Day(item.Registered), 100), new("Status", DriverStatus, 120, true)
                ], item => $"{item.Id} {session.Person(item.PersonId).Name} {session.Person(item.PersonId).NationalNumber}",
                "Search by driver ID, name or national number", DriverStatus, ["Active license", "No active license"]);
            page.AddRowAction("View details", ShowDriver, true);
            page.AddRowAction("Local license history", ShowLocalHistory);
            page.AddRowAction("International license history", ShowInternationalHistory);
            return page;
        }

        private void ShowDriver(Driver driver)
        {
            using var dialog = new EditDialog("Driver details", "", null, 435);
            var card = new PersonCard();
            card.ShowPerson(session.WithPhoto(session.Person(driver.PersonId)));
            dialog.AddContent(card);
            dialog.AddFacts(("Driver ID", driver.Id.ToString()), ("Registered", Day(driver.Registered)),
                ("Local license records", session.Licenses.Count(item => item.DriverId == driver.Id).ToString()),
                ("International license records", session.InternationalLicenses.Count(item => item.DriverId == driver.Id).ToString()));
            dialog.ShowDialog(this);
        }

        private void ShowLocalHistory(Driver driver)
        {
            using var dialog = new EditDialog("Local license history", $"{session.Person(driver.PersonId).Name} · Driver #{driver.Id}", null, 495, 850);
            var history = new RecordGrid<LocalLicense>(LocalColumns(false), "This driver has no local license records.") { Height = 318 };
            history.SetRows(session.Licenses.Where(item => item.DriverId == driver.Id).OrderByDescending(item => item.Id));
            history.RowOpened += (_, _) => ShowLocalLicense(history.Selected, dialog);
            dialog.AddContent(history);
            dialog.ShowDialog(this);
        }

        private void ShowInternationalHistory(Driver driver)
        {
            using var dialog = new EditDialog("International license history", $"{session.Person(driver.PersonId).Name} · Driver #{driver.Id}", null, 480, 800);
            var history = new RecordGrid<InternationalLicense>(InternationalColumns(false), "This driver has no international license records.") { Height = 300 };
            history.SetRows(session.InternationalLicenses.Where(item => item.DriverId == driver.Id).OrderByDescending(item => item.Id));
            history.RowOpened += (_, _) => ShowInternationalLicense(history.Selected, dialog);
            dialog.AddContent(history);
            dialog.ShowDialog(this);
        }
    }
}
