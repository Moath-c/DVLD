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
        private Control BuildDashboard()
        {
            DashboardSnapshot model=session.GetDashboard();
            var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,BackColor=Theme.Canvas};
            var panel=Theme.Table();
            panel.Dock=DockStyle.Top;
            panel.AutoSize=true;
            var tools=Theme.Flow();
            if (CanNavigate("applications"))
                tools.Controls.Add(DashboardAction("New local application",()=>CreateLocalApplication(()=>Navigate("applications")),true));
            if (CanNavigate("people"))
                tools.Controls.Add(DashboardAction("Add person",()=>EditPerson(null,()=>Navigate("people"))));
            if (model.TestsAllowed)
                tools.Controls.Add(DashboardAction("Test appointments",()=>Navigate("tests")));
            if (model.ReportsAllowed)
                tools.Controls.Add(DashboardAction("Open audit history",()=>
                {
                    Navigate("reports");
                    if(content.Controls[0] is TabControl reports) reports.SelectTab("Audit history");
                }));
            tools.Controls.Add(DashboardAction("Refresh",()=>Navigate("dashboard")));
            panel.Controls.Add(tools,0,panel.RowCount++);
            panel.Controls.Add(new MetricCards(3,
                ("Total people",model.Counts[0],"Person records"),("Total drivers",model.Counts[1],"Registered drivers"),
                ("Active licenses",model.Counts[2],"Current local licenses"),("Pending applications",model.Counts[3],"Awaiting processing"),
                ("Upcoming tests",model.Counts[4],"Future appointments"),("Detained licenses",model.Counts[5],"Open detentions")),0,panel.RowCount++);

            if (model.ReportsAllowed)
            {
                panel.Controls.Add(new DashboardCharts(
                    new DashboardChart("Application status","Current status · All applications",
                        ["Pending","Completed","Cancelled"],[model.Applications],"No applications yet."),
                    new DashboardChart("License issuance","Last six months",
                        model.Issuance.Select(month=>month.Month.ToString("MMM")).ToArray(),
                        [model.Issuance.Select(month=>month.Local).ToArray(),model.Issuance.Select(month=>month.International).ToArray()],
                        "No licenses issued in these six months.",["Local","International"]),
                    new DashboardChart("Test outcomes","Recorded results · All time",
                        ["Passed","Failed"],[model.Results],"No test results recorded.")),0,panel.RowCount++);
            }
            if (model.TestsAllowed)
            {
                panel.Controls.Add(Theme.Label("Upcoming appointments",Theme.SubheadingFont),0,panel.RowCount++);
                if (model.Upcoming.Count==0)
                    panel.Controls.Add(Theme.Label("No upcoming appointments.",Theme.BodyFont,Theme.Muted),0,panel.RowCount++);
                else
                {
                    var upcoming=new RecordGrid<AppointmentPreview>([
                        new("Scheduled",item=>Stamp(item.Time),100),new("Applicant",item=>item.Applicant,116),
                        new("Test",item=>item.Stage,90),new("Application",item=>item.ApplicationId,78)
                    ],"No upcoming appointments."){Height=155,Dock=DockStyle.Top,Margin=new Padding(0,0,0,10)};
                    upcoming.SetRows(model.Upcoming);
                    panel.Controls.Add(upcoming,0,panel.RowCount++);
                }
            }
            if (model.ReportsAllowed)
            {
                panel.Controls.Add(Theme.Label("Recent activity",Theme.SubheadingFont),0,panel.RowCount++);
                var activity=new RecordGrid<Activity>(ActivityColumns(),"No activity recorded."){Height=175,Dock=DockStyle.Top};
                activity.SetRows(model.Recent);
                panel.Controls.Add(activity,0,panel.RowCount++);
            }
            scroll.Controls.Add(panel);
            return scroll;
        }

        private static Button DashboardAction(string label, Action click, bool primary = false)
        {
            var button = Theme.Button(label, primary);
            button.Click += (_, _) => click();
            return button;
        }

        private static GridColumn<Activity>[] ActivityColumns() =>
        [
            new("Time", item => Stamp(item.Time), 112), new("Actor", item => item.Actor, 64),
            new("Area", item => item.Area, 112), new("Activity", item => item.Description, 230),
            new("Reference", item => item.Reference, 65)
        ];

        private Control BuildReports()
        {
            var recent = new GridPage<Activity>(() => session.GetDashboard().Recent, ActivityColumns(),
                item => $"{item.Actor} {item.Area} {item.Description} {item.Reference}", "Search recent activity");
            var audit = new GridPage<Activity>(() => session.Activity, ActivityColumns(),
                item => $"{item.Actor} {item.Area} {item.Description} {item.Reference} {Stamp(item.Time)}", "Search audit history",
                item => item.Area, session.AuditAreas().ToArray(), pagedSource: session.BrowseAudit,descending:true);
            audit.AddRowAction("View event", item =>
            {
                using var dialog = new EditDialog("Audit event", "", null, 390);
                dialog.AddFacts(("Time", Stamp(item.Time)), ("Actor", item.Actor), ("Area", item.Area),
                    ("Activity", item.Description), ("Reference", item.Reference));
                dialog.ShowDialog(this);
            }, true);

            var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(16, 7) };
            if (Theme.Dark)
            {
                tabs.DrawMode=TabDrawMode.OwnerDrawFixed;
                tabs.DrawItem+=(_,args)=>
                {
                    using var fill=new SolidBrush(args.Index==tabs.SelectedIndex?Theme.Selection:Theme.Header);
                    args.Graphics.FillRectangle(fill,args.Bounds);
                    TextRenderer.DrawText(args.Graphics,tabs.TabPages[args.Index].Text,Theme.BodyFont,args.Bounds,
                        Theme.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
                };
            }
            AddTab(tabs, "Statistics", new PortfolioReports(session));
            AddTab(tabs, "Recent activity", recent);
            AddTab(tabs, "Audit history", audit);
            return tabs;
        }

        private static void AddTab(TabControl tabs, string label, Control content)
        {
            var tab = new TabPage(label) { Name = label, Padding = new Padding(10), BackColor = Theme.Canvas, UseVisualStyleBackColor = false };
            tab.Controls.Add(content);
            content.Dock = DockStyle.Fill;
            tabs.TabPages.Add(tab);
        }
    }
}
