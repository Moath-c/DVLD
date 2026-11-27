using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using SortOrder = System.Windows.Forms.SortOrder;

namespace DVLD.Tests
{
    internal static partial class Program
    {
        private static void VerifyPagedSorting(Form workspace)
        {
            Click(workspace,"People");
            SearchNow(workspace,"QA-PAGE");
            SortOptions(workspace,"Filter records").SelectedItem="Without photo";
            var people = SortGrid(workspace);
            var personIds = ReadSortKeys("""
                SELECT PersonId FROM dvld.People
                WHERE NationalNumber LIKE N'QA-PAGE-%' AND ArchivedAtUtc IS NULL AND ProfilePhoto IS NULL
                ORDER BY FullName,PersonId
                """);
            VerifySortDirections(workspace,people,"People","Name",0,personIds);

            var size = SortOptions(workspace,"Page size");
            var descendingIds = personIds.Reverse().ToArray();
            size.SelectedItem="10 rows";
            Check(HasSort(people,"Name",SortOrder.Descending,0,descendingIds.Take(10)),
                "Changing the People page size retains descending SQL order");
            Click(workspace,"Next");
            Check(HasSort(people,"Name",SortOrder.Descending,0,descendingIds.Skip(10).Take(10)),
                "Next People page retains descending SQL order");
            Click(workspace,"Previous");
            Check(HasSort(people,"Name",SortOrder.Descending,0,descendingIds.Take(10)),
                "Previous People page retains descending SQL order");
            SearchNow(workspace,"QA-PAGE-1");
            var searchedIds = ReadSortKeys("""
                SELECT PersonId FROM dvld.People
                WHERE NationalNumber LIKE N'QA-PAGE-1%' AND ArchivedAtUtc IS NULL AND ProfilePhoto IS NULL
                ORDER BY FullName DESC,PersonId DESC
                """);
            Check(HasSort(people,"Name",SortOrder.Descending,0,searchedIds.Take(10)),
                "People search resets the page and retains descending SQL order");
            var filter = SortOptions(workspace,"Filter records");
            filter.SelectedItem="With photo";
            Check(people.Rows.Count==0,"Changing the People photo filter can yield an empty page");
            filter.SelectedItem="Without photo";
            Check(HasSort(people,"Name",SortOrder.Descending,0,searchedIds.Take(10)),
                "Restoring the People filter retains descending SQL order and the search");

            Click(workspace,"Applications");
            SearchNow(workspace,"QA Applicant");
            SortOptions(workspace,"Filter records").SelectedItem="Completed";
            VerifySortDirections(workspace,SortGrid(workspace),"Applications","ID",0,ReadSortKeys("""
                SELECT a.ApplicationId FROM dvld.Applications a JOIN dvld.People p ON p.PersonId=a.PersonId
                WHERE p.NationalNumber=N'QA-APPLICANT' AND a.StatusCode='COMPLETED'
                ORDER BY a.ApplicationId
                """));

            Click(workspace,"Tests");
            SearchNow(workspace,"QA Applicant");
            SortOptions(workspace,"Filter records").SelectedItem="Passed";
            VerifySortDirections(workspace,SortGrid(workspace),"Tests","ID",0,ReadSortKeys("""
                SELECT t.AppointmentId FROM dvld.TestAppointments t JOIN dvld.Tests r ON r.AppointmentId=t.AppointmentId
                JOIN dvld.Applications a ON t.ApplicationId=a.ApplicationId JOIN dvld.People p ON p.PersonId=a.PersonId
                WHERE p.NationalNumber=N'QA-APPLICANT' AND t.AppointmentStatus='RECORDED' AND r.Passed=1
                ORDER BY t.AppointmentId
                """));

            Click(workspace,"Reports and activity");
            Walk(workspace).OfType<TabControl>().Single().SelectTab("Audit history");
            SearchNow(workspace,"qa.admin");
            SortOptions(workspace,"Filter records").SelectedItem="PERSON";
            SortOptions(workspace,"Page size").SelectedItem="10 rows";
            var audit = SortGrid(workspace);
            var references = ReadSortKeys("""
                SELECT EntityKey FROM dvld.AuditLogs
                WHERE EntityType='PERSON' AND ActorName=N'qa.admin'
                ORDER BY EntityKey,AuditLogId
                """);
            VerifySortDirections(workspace,audit,"Audit","Reference",4,references,10);
            Click(workspace,"Next");
            Check(HasSort(audit,"Reference",SortOrder.Descending,4,references.Reverse().Skip(10).Take(10)),
                "Next Audit page retains descending SQL order and the actor and area filters");
        }

        private static ComboBox SortOptions(Form workspace,string name) =>
            Walk(workspace).OfType<ComboBox>().Single(box=>box.Visible&&box.AccessibleName==name);

        private static DataGridView SortGrid(Form workspace) =>
            Walk(workspace).OfType<DataGridView>().Single(grid=>grid.Visible);

        private static void VerifySortDirections(Form workspace,DataGridView grid,string screen,string header,int keyColumn,
            string[] expected,int pageSize=25)
        {
            Check(expected.Distinct().Count()>1,$"{screen} sorting fixture contains distinct SQL keys");
            var column = grid.Columns.Cast<DataGridViewColumn>().Single(item=>item.HeaderText==header);
            var click = typeof(DataGridView).GetMethod("OnColumnHeaderMouseClick",BindingFlags.Instance|BindingFlags.NonPublic);
            var args = new DataGridViewCellMouseEventArgs(column.Index,-1,0,0,new MouseEventArgs(MouseButtons.Left,1,0,0,0));
            click.Invoke(grid,[args]);
            Check(HasSort(grid,header,SortOrder.Ascending,keyColumn,expected.Take(pageSize)),
                $"{screen} first header click displays ascending SQL order and the ascending indicator");
            Capture(workspace,screen.ToLowerInvariant()+"-sort-ascending");
            click.Invoke(grid,[args]);
            Check(HasSort(grid,header,SortOrder.Descending,keyColumn,expected.Reverse().Take(pageSize)),
                $"{screen} second header click displays descending SQL order and the descending indicator");
            Capture(workspace,screen.ToLowerInvariant()+"-sort-descending");
        }

        private static bool HasSort(DataGridView grid,string header,SortOrder direction,int keyColumn,IEnumerable<string> expected) =>
            grid.Columns.Cast<DataGridViewColumn>().Single(column=>column.HeaderText==header).HeaderCell.SortGlyphDirection==direction &&
            grid.Rows.Cast<DataGridViewRow>().Select(row=>Convert.ToString(row.Cells[keyColumn].Value)).SequenceEqual(expected);

        private static string[] ReadSortKeys(string sql)
        {
            using var db = new SqlConnection(connection);
            db.Open();
            using var command = new SqlCommand(sql,db);
            using var reader = command.ExecuteReader();
            var keys = new List<string>();
            while (reader.Read())
                keys.Add(Convert.ToString(reader.GetValue(0)));
            return keys.ToArray();
        }
    }
}
