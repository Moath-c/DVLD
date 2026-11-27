using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security;
using System.Windows.Forms;
using DVLD.Business;
using DVLD.Presentation.Controls;

namespace DVLD.Presentation
{
    internal sealed class PortfolioReports : UserControl
    {
        private readonly WorkspaceService session;
        private readonly ComboBox kind;
        private readonly ComboBox period;
        private readonly Label totals;
        private readonly RecordGrid<ReportLine> grid;
        private static readonly int[] Days=[30,90,365,0];

        public PortfolioReports(WorkspaceService session)
        {
            this.session=session;
            BackColor=Theme.Canvas;
            var layout=Theme.Table();
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var filters=Theme.Flow();
            filters.Controls.Add(Theme.Label("Report"));
            kind=Choice("Report type",["Applications","License issuance","Test outcomes"],172);
            filters.Controls.Add(kind);
            filters.Controls.Add(Theme.Label("Period"));
            period=Choice("Report period",["Last 30 days","Last 90 days","Last 365 days","All history"],146);
            filters.Controls.Add(period);
            var export=Theme.Button("&Export report",true);
            export.Click+=(_,_)=>Export();
            filters.Controls.Add(export);
            layout.Controls.Add(filters,0,0);

            totals=Theme.Label("",Theme.BoldFont);
            totals.Margin=new Padding(0,4,0,9);
            layout.Controls.Add(totals,0,1);
            grid=new RecordGrid<ReportLine>([
                new("Category",row=>row.Category,315),new("Status / reason",row=>row.Outcome,125),
                new("Records",row=>row.Quantity,55),new("Currency",row=>row.Currency,58),
                new("Recorded fees",row=>session.Money(row.Fees,row.Currency),105)
            ],"No records in this reporting period.");
            layout.Controls.Add(grid,0,2);
            Controls.Add(layout);
            kind.SelectedIndexChanged+=(_,_)=>RefreshView();
            period.SelectedIndexChanged+=(_,_)=>RefreshView();
            SizeChanged+=(_,_)=>totals.MaximumSize=new Size(Math.Max(100,Width-6),0);
            RefreshView();
        }

        private static ComboBox Choice(string name,string[] values,int width)
        {
            var combo=new ComboBox{AccessibleName=name,Width=width,DropDownStyle=ComboBoxStyle.DropDownList,Margin=new Padding(0,3,12,6)};
            combo.Items.AddRange(values);
            combo.SelectedIndex=0;
            return combo;
        }

        private ReportDocument LoadReport()=>session.BuildReport((string)kind.SelectedItem,Days[period.SelectedIndex]);

        private void RefreshView()
        {
            var report=LoadReport();
            grid.SetRows(report.Rows);
            var fees=report.CurrencyTotals.Select(row=>session.Money(row.Fees,row.Currency));
            totals.Text=string.Join("  ·  ",new[]{report.Period,$"{report.Total:N0} records"}.Concat(fees));
        }

        private void Export()
        {
            session.DemandRead(WorkspaceService.ViewAudit);
            using var picker=new SaveFileDialog
            {
                Title="Export aggregate report",Filter="PDF report|*.pdf|Excel workbook|*.xlsx|CSV data|*.csv",
                AddExtension=true,OverwritePrompt=true,FileName="DVLD "+kind.SelectedItem
            };
            if (picker.ShowDialog(FindForm())!=DialogResult.OK) return;
            try
            {
                ReportExport.Write(picker.FileName,LoadReport(),(ExportFormat)(picker.FilterIndex-1));
                EditDialog.ShowMessage(FindForm(),"Export complete","The report was saved.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
            {
                EditDialog.ShowMessage(FindForm(),"Export unavailable","Choose a writable location and a file extension matching the selected export type.");
            }
        }
    }
}
