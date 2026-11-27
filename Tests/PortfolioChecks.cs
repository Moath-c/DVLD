using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using DVLD.Business;
using DVLD.Presentation;

namespace DVLD.Tests
{
    internal static partial class Program
    {
        private static void VerifyPortfolio(WorkspaceService service)
        {
            var dashboard=service.GetDashboard();
            Check(dashboard.ReportsAllowed && dashboard.TestsAllowed && dashboard.Counts.SequenceEqual(service.DashboardCounts)
                && dashboard.Results[0]==4 && dashboard.Results[1]==1,
                "Dashboard charts and counts reflect the verified test results in SQL");
            Check(dashboard.Issuance.Count==6 && dashboard.Issuance.Sum(month=>month.Local)==4
                && dashboard.Issuance.Sum(month=>month.International)==2,"Monthly issuance separates local and international history");
            Check(dashboard.Recent.Count<=service.Settings.RecentActivityLimit,"Dashboard fetches only configured recent events");
            var pending=service.BrowseApplications(new PageRequest("",1,10,filter:"Pending")).Rows.Single();
            var booked=service.ScheduleTest(pending,TestStage.Vision,DateTime.Now.AddDays(1),"Dashboard appointment fixture");
            var upcoming=service.GetDashboard();
            Check(upcoming.Counts[4]==1 && upcoming.Upcoming.Any(row=>row.Id==booked.Id &&
                row.Applicant=="QA Applicant" && row.Stage=="Vision"),"Dashboard upcoming appointments reflect an actual scheduled test");

            for(int index=0;index<23;index++)
            {
                var entry=Person($"QA-PAGE-{index:D2}",$"QA Page {index:D2}");
                service.SavePerson(entry);
            }
            var first=service.BrowsePeople(new PageRequest("qa-page",1,10,1,descending:true,filter:"Without photo"));
            var second=service.BrowsePeople(new PageRequest("qa-page",2,10,1,descending:true,filter:"Without photo"));
            Check(first.Total==23 && second.Total==23 && first.Rows.Count==10 && second.Rows.Count==10 &&
                first.Rows[0].Name=="QA Page 22" && second.Rows[0].Name=="QA Page 12" &&
                !first.Rows.Select(p=>p.Id).Intersect(second.Rows.Select(p=>p.Id)).Any(),
                "Server paging preserves requested sort, search, filter and counts");
            var last=service.BrowsePeople(new PageRequest("QA-PAGE",3,10,1,descending:true,filter:"Without photo"));
            Check(last.Rows.Count==3 && last.Total==23 && last.Rows.All(p=>p.Photo==null),
                "Last people page carries only metadata and exact match count");
            var noMatch=service.BrowsePeople(new PageRequest("QA-PAGE-%_",1,10,10000));
            Check(noMatch.Total==0,"Search wildcards are literal and unsupported sort columns use a fixed fallback");
            Check(service.BrowseApplications(new PageRequest("QA Applicant",1,10,filter:"Completed")).Total>=4,
                "Application paging applies its status and applicant searches");
            Check(service.BrowseAppointments(new PageRequest("QA Applicant",1,10,filter:"Closed")).Total==1,
                "Test paging preserves the Closed filter");
            var audit=service.BrowseAudit(new PageRequest("",1,10,descending:true,filter:"DETENTION"));
            Check(audit.Total==2 && audit.Rows.All(row=>row.Area=="DETENTION"),"Audit paging filters events on the server");

            var report=service.BuildReport("License issuance",30);
            Check(report.Total==6 && report.Rows.All(row=>row.Currency=="USD") && report.Period.EndsWith("UTC")
                && report.Rows.Any(row=>row.Outcome=="Damaged replacement"),
                "Filtered licensing report groups actual database counts and currencies");
            VerifyExports(report);
        }

        private static void VerifyExports(ReportDocument report)
        {
            string folder=Path.Combine(Path.GetTempPath(),"DvldExports-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var csv=Path.Combine(folder,"licenses.csv");
            var xlsx=Path.Combine(folder,"licenses.xlsx");
            var pdf=Path.Combine(folder,"licenses.pdf");
            ReportExport.Write(csv,report,ExportFormat.Csv);
            ReportExport.Write(xlsx,report,ExportFormat.Xlsx);
            ReportExport.Write(pdf,report,ExportFormat.Pdf);
            string csvText=File.ReadAllText(csv);
            Check(csvText.Contains("DVLD | License issuance") && csvText.Contains("Generated") &&
                csvText.Contains("\"Total records\",\"\",\"\",6") && csvText.Contains("\"USD\"") &&
                csvText.StartsWith("\"DVLD | License issuance\",,,,",StringComparison.Ordinal) &&
                !csvText.Contains("QA Applicant") && !csvText.Contains("qa.admin"),"CSV includes rectangular report metadata and totals without personal fields");
            XNamespace spreadsheet="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            string sheet=ReadSheet(xlsx);
            var cells=XDocument.Parse(sheet);
            Check(cells.Descendants(spreadsheet+"t").Any(cell=>cell.Value=="DVLD | License issuance") &&
                cells.Descendants(spreadsheet+"t").Any(cell=>cell.Value=="USD") &&
                cells.Descendants(spreadsheet+"v").Any(cell=>cell.Value=="6"),"XLSX is a real workbook with text and numeric cells");
            string pdfText=Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(pdf));
            VerifyPdf(pdfText,1);
            Check(pdfText.StartsWith("%PDF-1.4",StringComparison.Ordinal),"PDF has a valid page tree and rendered report page");

            // Test the writer's data encoding with explicit guard strings. These are never DB report fixtures.
            var rows=new List<ReportLine>{new ReportLine(" =1+1","Report data","JOD",2,15.125m)};
            rows.AddRange(Enumerable.Range(1,45).Select(n=>new ReportLine("Category "+n,"Completed","USD",1,0)));
            var formatting=new ReportDocument("Writer QA",report.Period,report.GeneratedUtc,rows);
            csv=Path.Combine(folder,"writer-qa.csv");
            xlsx=Path.Combine(folder,"writer-qa.xlsx");
            pdf=Path.Combine(folder,"writer-qa.pdf");
            ReportExport.Write(csv,report,ExportFormat.Csv);
            ReportExport.Write(csv,formatting,ExportFormat.Csv);
            ReportExport.Write(xlsx,formatting,ExportFormat.Xlsx);
            ReportExport.Write(pdf,formatting,ExportFormat.Pdf);
            Check(File.ReadAllText(csv).Contains("\"' =1+1\"") && File.ReadAllText(csv).Contains("15.125"),
                "CSV neutralizes spreadsheet expressions and retains three decimal places");
            var xml=XDocument.Parse(ReadSheet(xlsx));
            Check(!xml.Descendants(spreadsheet+"f").Any() && xml.Descendants(spreadsheet+"t").Any(node=>node.Value==" =1+1")
                && xml.Descendants(spreadsheet+"v").Any(node=>node.Value=="15.125"),"XLSX stores input as inline strings and exact numeric text");
            VerifyPdf(Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(pdf)),2);
            Check(true,"Multi-page PDF includes a rendered page for each part");
            try
            {
                ReportExport.Write(csv,formatting,ExportFormat.Xlsx);
                throw new InvalidOperationException("Mismatched export format was accepted.");
            }
            catch (ArgumentException) { Check(File.ReadAllText(csv).StartsWith("\"DVLD"),"A mismatched extension leaves the destination intact"); }
            Console.WriteLine("Verified report fixtures: "+folder);
        }

        private static string ReadSheet(string path)
        {
            using var file=File.OpenRead(path);
            using var zip=new ZipArchive(file);
            if (zip.GetEntry("[Content_Types].xml")==null || zip.GetEntry("xl/workbook.xml")==null)
                throw new InvalidOperationException("Workbook package is missing mandatory parts.");
            using var reader=new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml").Open());
            return reader.ReadToEnd();
        }

        private static void VerifyPdf(string document,int pages)
        {
            var start=Regex.Match(document,@"startxref\n(\d+)\n%%EOF");
            int offset=int.Parse(start.Groups[1].Value,CultureInfo.InvariantCulture);
            if (document.Substring(offset,4)!="xref" || !document.Contains("/Count "+pages+" /Kids"))
                throw new InvalidOperationException("PDF cross-reference or page count is invalid.");
            var images=Regex.Matches(document,@"/DCTDecode /Length (\d+) >>\nstream\n");
            if (images.Count!=pages) throw new InvalidOperationException("PDF render streams are missing.");
            foreach (Match image in images)
            {
                int length=int.Parse(image.Groups[1].Value,CultureInfo.InvariantCulture);
                var bytes=Encoding.GetEncoding(28591).GetBytes(document.Substring(image.Index+image.Length,length));
                using var stream=new MemoryStream(bytes);
                using var raster=Image.FromStream(stream);
                if (raster.Width!=1224 || raster.Height!=1584)
                    throw new InvalidOperationException("PDF render stream has the wrong dimensions.");
            }
        }
    }
}
