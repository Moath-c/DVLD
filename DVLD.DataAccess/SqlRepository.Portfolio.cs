using System;
using System.Collections.Generic;

namespace DVLD.DataAccess
{
    public sealed partial class SqlRepository
    {
        private const string PersonFields = """
            PersonId,NationalNumber,FullName,BirthDate,CountryCode,Phone,Email,MailingAddress,ArchivedAtUtc,
            CONVERT(bit,CASE WHEN ProfilePhoto IS NULL THEN 0 ELSE 1 END) AS HasPhoto
            """;
        private const string ActivityFields = "OccurredAtUtc,ActorName,ActionCode,EntityType,EntityKey,Details";

        public Row PersonSummary(int id) =>
            One("SELECT " + PersonFields + " FROM dvld.People WHERE PersonId=@id", Id("id", id));

        public List<Row> BrowsePeople(string term, string filter, int offset, int take, int sort, bool descending) =>
            Browse(
                "SELECT " + PersonFields + """
                    ,COUNT_BIG(*) OVER() AS ResultCount
                    FROM dvld.People
                    WHERE ArchivedAtUtc IS NULL AND
                      (@filter IS NULL OR (@filter=N'With photo' AND ProfilePhoto IS NOT NULL) OR
                       (@filter=N'Without photo' AND ProfilePhoto IS NULL))
                      AND (@term=N'' OR CHARINDEX(@term, CONCAT(PersonId,N' ',FullName,N' ',NationalNumber,N' ',Phone,N' ',Email)
                        COLLATE Latin1_General_100_CI_AS_SC)>0)
                    """,
                ["PersonId", "FullName", "NationalNumber", "BirthDate", "Phone", "Email"], sort, "FullName", "PersonId",
                term, filter, offset, take, descending);

        public List<Row> BrowseAudit(string term, string filter, int offset, int take, int sort, bool descending) =>
            Browse(
                "SELECT " + ActivityFields + """
                    ,COUNT_BIG(*) OVER() AS ResultCount
                    FROM reporting.vw_AuditHistory
                    WHERE (@filter IS NULL OR EntityType=@filter)
                    AND (@term=N'' OR CHARINDEX(@term, CONCAT(ActorName,N' ',EntityType,N' ',COALESCE(Details,ActionCode),N' ',EntityKey,N' ',
                        CONVERT(varchar(30),OccurredAtUtc,126),N' ',CONVERT(varchar(11),OccurredAtUtc,106),N' ',
                        CONVERT(varchar(5),OccurredAtUtc,108)) COLLATE Latin1_General_100_CI_AS_SC)>0)
                    """,
                ["OccurredAtUtc","ActorName","EntityType","COALESCE(Details,ActionCode)","EntityKey"], sort,
                "OccurredAtUtc", "AuditLogId", term, filter, offset, take, descending);

        public List<Row> BrowseApplications(string term,string filter,int offset,int take,int sort,bool descending) =>
            Browse("""
                SELECT v.ApplicationId,v.PersonId,v.ApplicationTypeCode,v.ApplicationTypeName,v.ClassCode,v.ClassName,v.FullName,
                    v.StatusCode,v.CreatedAtUtc,v.ApplicationFee,v.CurrencyCode,a.Notes,r.LicenseId AS RenewalSourceId,
                    COUNT_BIG(*) OVER() AS ResultCount
                FROM reporting.vw_Applications v JOIN dvld.Applications a ON a.ApplicationId=v.ApplicationId
                LEFT JOIN dvld.RenewalRequests r ON r.ApplicationId=v.ApplicationId
                WHERE (@filter IS NULL OR v.StatusCode=@filter) AND (@term=N'' OR CHARINDEX(@term,
                    CONCAT(v.ApplicationId,N' ',v.FullName,N' ',v.NationalNumber,N' ',v.ApplicationTypeName,N' ',
                        v.ClassCode,N' ',v.ClassName) COLLATE Latin1_General_100_CI_AS_SC)>0)
                """,["v.ApplicationId","v.FullName","v.ApplicationTypeName","v.ClassName","v.CreatedAtUtc","v.StatusCode"],
                sort,"v.ApplicationId","v.ApplicationId",term,filter,offset,take,descending);

        public List<Row> BrowseAppointments(string term,string filter,int offset,int take,int sort,bool descending) =>
            Browse("""
                SELECT v.AppointmentId,v.ApplicationId,v.TestTypeCode,v.AttemptNumber,v.PreviousAppointmentId,v.ScheduledAtUtc,
                    v.AppointmentStatus,v.Passed,v.TestFee,v.CurrencyCode,t.Notes,r.Score,r.ResultNotes,v.FullName,
                    COUNT_BIG(*) OVER() AS ResultCount
                FROM reporting.vw_TestHistory v JOIN dvld.TestAppointments t ON t.AppointmentId=v.AppointmentId
                LEFT JOIN dvld.Tests r ON r.AppointmentId=v.AppointmentId
                WHERE (@filter IS NULL OR v.DisplayStatus=@filter) AND (@term=N'' OR CHARINDEX(@term,
                    CONCAT(v.AppointmentId,N' ',v.ApplicationId,N' ',v.FullName,N' ',v.TestTypeCode)
                       COLLATE Latin1_General_100_CI_AS_SC)>0)
                """,["v.AppointmentId","v.ApplicationId","v.FullName","v.TestTypeCode","v.ScheduledAtUtc","v.DisplayStatus","v.TestFee"],
                sort,"v.AppointmentId","v.AppointmentId",term,filter,offset,take,descending);

        private List<Row> Browse(string sql, string[] allowedSorts, int sort, string fallbackSort, string uniqueKey,
            string term, string filter, int offset, int take, bool descending)
        {
            // Sort expressions and key names come only from the repository's static allowlists.
            string field = sort >= 0 && sort < allowedSorts.Length ? allowedSorts[sort] : fallbackSort;
            string direction = descending ? " DESC" : " ASC";
            string tieBreaker = field == uniqueKey ? "" : ", " + uniqueKey + direction;
            return Query(sql + "\nORDER BY " + field + direction + tieBreaker + " OFFSET @offset ROWS FETCH NEXT @take ROWS ONLY",
                N("term", term, 160), N("filter", filter, 48), Id("offset", offset), Id("take", take));
        }

        public List<Row> AuditAreas() =>
            Query("SELECT DISTINCT EntityType FROM reporting.vw_AuditHistory ORDER BY EntityType");
        public List<Row> RecentAudit(int limit) => Query(
            "SELECT TOP(@limit) " + ActivityFields + " FROM reporting.vw_AuditHistory ORDER BY OccurredAtUtc DESC,AuditLogId DESC",
            Id("limit", limit));

        public List<Row> UpcomingAppointments(DateTime now) => Query("""
            SELECT TOP(6) t.AppointmentId,t.ApplicationId,p.FullName,t.TestTypeCode,t.ScheduledAtUtc
            FROM dvld.TestAppointments t JOIN dvld.Applications a ON a.ApplicationId=t.ApplicationId
            JOIN dvld.People p ON p.PersonId=a.PersonId
            WHERE t.AppointmentStatus='OPEN' AND a.StatusCode='PENDING' AND t.ScheduledAtUtc>=@now
            ORDER BY t.ScheduledAtUtc,t.AppointmentId
            """, Time("now",now));

        public List<Row> IssuanceMonths(DateTime start, DateTime end) => Query("""
            SELECT DATEFROMPARTS(YEAR(IssuedOn),MONTH(IssuedOn),1) AS MonthStart, Kind, COUNT_BIG(*) AS Total
            FROM (
                SELECT IssuedOn,'Local' AS Kind FROM dvld.Licenses WHERE IssuedOn>=@start AND IssuedOn<@end
                UNION ALL
                SELECT IssuedOn,'International' FROM dvld.InternationalLicenses WHERE IssuedOn>=@start AND IssuedOn<@end
            ) records
            GROUP BY DATEFROMPARTS(YEAR(IssuedOn),MONTH(IssuedOn),1),Kind
            """, Day("start",start),Day("end",end));

        public List<Row> Report(string kind, DateTime start, DateTime end)
        {
            string sql = kind switch
            {
                "Applications" => """
                    SELECT ApplicationTypeName AS Category,StatusCode AS Outcome,CurrencyCode,
                        COUNT_BIG(*) AS Quantity,SUM(ApplicationFee) AS Fees
                    FROM reporting.vw_Applications WHERE CreatedAtUtc>=@start AND CreatedAtUtc<@end
                    GROUP BY ApplicationTypeName,StatusCode,CurrencyCode
                    ORDER BY Category,Outcome,CurrencyCode
                    """,
                "License issuance" => """
                    SELECT Category,Outcome,CurrencyCode,COUNT_BIG(*) AS Quantity,SUM(Fee) AS Fees
                    FROM (
                        SELECT 'Local issuance fee' AS Category,IssueReasonCode AS Outcome,IssueCurrencyCode AS CurrencyCode,IssueFee AS Fee
                        FROM reporting.vw_LocalLicenseHistory WHERE IssuedOn>=CONVERT(date,@start) AND IssuedOn<CONVERT(date,@end)
                        UNION ALL
                        SELECT 'International application fee','INTERNATIONAL',CurrencyCode,ApplicationFee
                        FROM reporting.vw_InternationalLicenseHistory WHERE IssuedOn>=CONVERT(date,@start) AND IssuedOn<CONVERT(date,@end)
                    ) records
                    GROUP BY Category,Outcome,CurrencyCode ORDER BY Category,Outcome,CurrencyCode
                    """,
                "Test outcomes" => """
                    SELECT TestTypeName AS Category,DisplayStatus AS Outcome,CurrencyCode,COUNT_BIG(*) AS Quantity,SUM(TestFee) AS Fees
                    FROM reporting.vw_TestHistory WHERE ScheduledAtUtc>=@start AND ScheduledAtUtc<@end
                    GROUP BY TestTypeName,DisplayStatus,CurrencyCode ORDER BY Category,Outcome,CurrencyCode
                    """,
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            return Query(sql, Time("start",start), Time("end",end));
        }
    }
}
