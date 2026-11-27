using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DVLD.Presentation.Controls;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal sealed partial class WorkspaceForm
    {
        private Control BuildTests()
        {
            var page = new GridPage<TestAppointment>(() => session.Appointments.OrderByDescending(item => item.Id),
                TestColumns(true), item => $"{item.Id} {item.ApplicationId} {session.Person(session.Application(item.ApplicationId).PersonId).Name} {item.Stage}",
                "Search by appointment ID, application ID, applicant or test", AppointmentStatus, ["Scheduled", "Passed", "Failed", "Closed"],
                pagedSource:session.BrowseAppointments,descending:true);
            page.AddAction("Schedule vision", () => ScheduleTest(TestStage.Vision, null, page.RefreshRecords), true);
            page.AddAction("Schedule written", () => ScheduleTest(TestStage.Written, null, page.RefreshRecords));
            page.AddAction("Schedule practical", () => ScheduleTest(TestStage.Practical, null, page.RefreshRecords));
            page.AddAction("Test types and fees", () => ConfigureFees("Test types and fees", "Tests", session.TestTypes));
            page.AddRowAction("Appointment details", ShowAppointment, true);
            page.AddRowAction("Record result", item => RecordTest(item, page.RefreshRecords));
            page.AddRowAction("Retake failed test", item =>
            {
                if (item.Outcome != TestOutcome.Failed)
                {
                    ShowFailure("Select a failed appointment to schedule a retake.");
                    return;
                }
                ScheduleTest(item.Stage, session.Application(item.ApplicationId), page.RefreshRecords, item.Id);
            });
            page.AddRowAction("Application progress", item => ShowTestProgress(session.Application(item.ApplicationId)));
            return page;
        }

        private GridColumn<TestAppointment>[] TestColumns(bool showApplicant)
        {
            GridColumn<TestAppointment>[] common =
            [
                new("Test", item => item.Stage.ToString(), 95), new("Scheduled for", item => Stamp(item.ScheduledFor), 130),
                new("Result", AppointmentStatus, 90, true), new("Fee", item => Fee(item.Fee,item.Currency), 92)
            ];
            return showApplicant
                ? [new("ID", item => item.Id, 65), new("App. ID", item => item.ApplicationId, 65),
                    new("Applicant", item => item.ApplicantName, 135), ..common]
                : [new("ID", item => item.Id, 65), .. common];
        }

        private static string AppointmentStatus(TestAppointment item) => item.Outcome.ToString();

        private sealed class ChoiceItem<T>(T value, string display)
        {
            public T Value { get; } = value;
            public string Display { get; } = display;
        }

        private ChoiceItem<LicenseApplication> ApplicationChoice(LicenseApplication item) =>
            new ChoiceItem<LicenseApplication>(item, $"#{item.Id} · {session.Person(item.PersonId).Name} · {session.Class(item.ClassCode).Name}");

        private void ScheduleTest(TestStage stage, LicenseApplication preset, Action refresh, int? previous = null)
        {
            var candidates = session.Applications.Where(item => session.NextStage(item) == stage &&
                !session.TestHistory(item.Id).Any(test => test.Stage == stage && test.Outcome == TestOutcome.Scheduled))
                .Where(item => preset == null || item.Id == preset.Id)
                .OrderByDescending(item => item.Id).Select(ApplicationChoice).ToArray();
            if (candidates.Length == 0 || (preset != null && !candidates.Any(item => item.Value.Id == preset.Id)))
            {
                ShowFailure($"No application is available for a {stage.ToString().ToLowerInvariant()} test. Check its progress and existing appointments.");
                return;
            }

            var heading = preset == null ? $"Schedule {stage.ToString().ToLowerInvariant()} test" : $"Retake {stage.ToString().ToLowerInvariant()} test";
            var fee = session.TestTypes.Single(item => item.Code == stage.ToString().ToUpperInvariant());
            using var dialog = new EditDialog(heading, $"Appointment fee: {Fee(fee)}.", "&Schedule", 455);
            var application = dialog.Choice("&Application", candidates, nameof(ChoiceItem<LicenseApplication>.Display),
                candidates.FirstOrDefault(item => item.Value.Id == preset?.Id));
            var date = dialog.Date("&Date", DateTime.Today.AddDays(1));
            date.MinDate = DateTime.Today;
            var time = dialog.Date("&Time", DateTime.Today.AddHours(10), includeTime: true);
            time.CustomFormat = "HH:mm";
            time.ShowUpDown = true;
            var notes = dialog.TextField("&Notes", multiline: true);
            dialog.SaveChanges = () => session.ScheduleTest(EditDialog.Select<ChoiceItem<LicenseApplication>>(application, "an application").Value,
                stage, date.Value.Date.Add(time.Value.TimeOfDay), notes.Text.Trim(), previous);
            Save(dialog, $"{stage} test appointment scheduled.", refresh);
        }

        private void ShowAppointment(TestAppointment appointment)
        {
            using var dialog = new EditDialog("Appointment details", "", null, 460);
            var application = session.Application(appointment.ApplicationId);
            dialog.AddFacts(("Appointment ID", appointment.Id.ToString()), ("Application ID", application.Id.ToString()),
                ("Applicant", session.Person(application.PersonId).Name), ("Test", appointment.Stage.ToString()),
                ("Scheduled for", Stamp(appointment.ScheduledFor)), ("Result", AppointmentStatus(appointment)),
                ("Fee", Fee(appointment.Fee, appointment.Currency)), ("Attempt", appointment.Attempt.ToString()),
                ("Previous appointment", appointment.PreviousAppointmentId?.ToString()), ("Score", appointment.Score?.ToString()), ("Notes", appointment.Notes));
            dialog.ShowDialog(this);
        }

        private void RecordTest(TestAppointment appointment, Action refresh)
        {
            if (AppointmentStatus(appointment) != "Scheduled")
            {
                ShowFailure("Select an open appointment to record a result.");
                return;
            }
            using var dialog = new EditDialog("Record test result", $"{appointment.Stage} · Application #{appointment.ApplicationId}", "&Record result", 425);
            var outcome = dialog.Choice("&Result", new[] { TestOutcome.Passed, TestOutcome.Failed });
            outcome.SelectedIndex = -1;
            var score = dialog.Number("&Score (optional, -1 leaves blank)", -1, 100, -1);
            var taken = dialog.Date("&Test taken at", DateTime.Now, includeTime: true);
            // Seconds matter when a result is recorded shortly after the appointment.
            taken.CustomFormat = "dd MMM yyyy HH:mm:ss";
            var notes = dialog.TextField("&Result notes", multiline: true);
            dialog.SaveChanges = () => session.RecordTest(appointment, EditDialog.Select<TestOutcome>(outcome, "a test result"),
                notes.Text.Trim(), score.Value < 0 ? null : (int?)score.Value, taken.Value);
            Save(dialog, $"{appointment.Stage} test result recorded.", refresh);
        }

        private void ShowTestProgress(LicenseApplication application)
        {
            var required = session.RequiredStages(application);
            if (required.Count == 0)
            {
                ShowFailure("This service has no required tests.");
                return;
            }

            using var dialog = new EditDialog("Test progress and history",
                $"{session.Person(application.PersonId).Name} · Application #{application.Id} · {application.Status}", null, 570, 740);
            var history = session.TestHistory(application.Id).ToArray();
            string Progress(TestStage stage)
            {
                if (session.HasPassed(application.Id, stage))
                    return "Passed";
                var attempt = history.FirstOrDefault(item => item.Stage == stage);
                return attempt == null ? "Awaiting appointment" : AppointmentStatus(attempt);
            }

            dialog.AddFacts(required.Select(stage => (stage.ToString(), Progress(stage))).Append(("Next step", application.Status switch
            {
                ApplicationState.Cancelled => "Application closed",
                ApplicationState.Completed => "Local license issued",
                _ => session.NextStage(application) is TestStage stage ? $"{stage} test" : "Ready to issue in Local licenses"
            })).ToArray());
            var heading = Theme.Label("Attempt history", Theme.SubheadingFont);
            heading.Margin = new Padding(0, 12, 0, 5);
            dialog.AddContent(heading);
            var grid = new RecordGrid<TestAppointment>(TestColumns(false), "No test attempts yet.") { Height = 205, Margin = new Padding(0, 0, 10, 0) };
            grid.SetRows(history);
            dialog.AddContent(grid);
            dialog.ShowDialog(this);
        }
    }
}
