using System;
using System.Collections.Generic;
using System.Linq;

namespace DVLD.Business
{
    public sealed class PageRequest(string term,int number,int size,int sort=-1,bool descending=false,string filter=null)
    {
        public string Term { get; } = term ?? "";
        public int Number { get; } = number;
        public int Size { get; } = size;
        public int Sort { get; } = sort;
        public bool Descending { get; } = descending;
        public string Filter { get; } = filter;
    }

    public sealed class RecordPage<T>(IReadOnlyList<T> rows,long total)
    {
        public IReadOnlyList<T> Rows { get; } = rows;
        public long Total { get; } = total;
    }

    public sealed class AppointmentPreview(int id,int application,string applicant,string stage,DateTime time)
    {
        public int Id { get; } = id;
        public int ApplicationId { get; } = application;
        public string Applicant { get; } = applicant;
        public string Stage { get; } = stage;
        public DateTime Time { get; } = time;
    }

    public sealed class IssuanceMonth(DateTime month,int local,int international)
    {
        public DateTime Month { get; } = month;
        public int Local { get; } = local;
        public int International { get; } = international;
    }

    public sealed class DashboardSnapshot(int[] counts,int[] applicationCounts,int[] results,IReadOnlyList<IssuanceMonth> issuance,
        IReadOnlyList<AppointmentPreview> upcoming,IReadOnlyList<Activity> recent,bool reportsAllowed,bool testsAllowed)
    {
        public int[] Counts { get; } = counts;
        public int[] Applications { get; } = applicationCounts;
        public int[] Results { get; } = results;
        public IReadOnlyList<IssuanceMonth> Issuance { get; } = issuance;
        public IReadOnlyList<AppointmentPreview> Upcoming { get; } = upcoming;
        public IReadOnlyList<Activity> Recent { get; } = recent;
        public bool ReportsAllowed { get; } = reportsAllowed;
        public bool TestsAllowed { get; } = testsAllowed;
    }

    public sealed class ReportLine(string category,string outcome,string currency,long quantity,decimal fees)
    {
        public string Category { get; } = category;
        public string Outcome { get; } = outcome;
        public string Currency { get; } = currency;
        public long Quantity { get; } = quantity;
        public decimal Fees { get; } = fees;
    }

    public sealed class ReportDocument(string title,string period,DateTime generatedUtc,IReadOnlyList<ReportLine> rows)
    {
        public string Title { get; } = title;
        public string Period { get; } = period;
        public DateTime GeneratedUtc { get; } = generatedUtc;
        public IReadOnlyList<ReportLine> Rows { get; } = rows;
        public long Total => Rows.Sum(row=>row.Quantity);
        public IEnumerable<ReportLine> CurrencyTotals => Rows.GroupBy(row=>row.Currency).OrderBy(group=>group.Key)
            .Select(group=>new ReportLine("Fee total","",group.Key,group.Sum(row=>row.Quantity),group.Sum(row=>row.Fees)));
    }
}
