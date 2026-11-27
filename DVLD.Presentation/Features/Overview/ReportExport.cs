using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal enum ExportFormat { Pdf, Xlsx, Csv }

    // Fixed, aggregate columns keep operational identity data outside all export formats.
    internal static partial class ReportExport
    {
        private static readonly string[] Headers=["Category","Status / reason","Currency","Records","Recorded fees"];

        public static void Write(string path,ReportDocument report,ExportFormat format)
        {
            string extension=format switch { ExportFormat.Pdf=>".pdf",ExportFormat.Xlsx=>".xlsx",ExportFormat.Csv=>".csv",
                _=>throw new ArgumentOutOfRangeException(nameof(format)) };
            if (!string.Equals(Path.GetExtension(path),extension,StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Select the matching file extension.",nameof(path));
            string destination=Path.GetFullPath(path);
            string temporary=Path.Combine(Path.GetDirectoryName(destination),".dvld-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using (var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    switch (format)
                    {
                        case ExportFormat.Pdf: Pdf(file,report); break;
                        case ExportFormat.Xlsx: Xlsx(file,report); break;
                        case ExportFormat.Csv: Csv(file,report); break;
                    }
                }
                if (File.Exists(destination)) File.Replace(temporary,destination,null);
                else File.Move(temporary,destination);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private static string Timestamp(ReportDocument report)=>report.GeneratedUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'",CultureInfo.InvariantCulture);
        private static IEnumerable<object[]> Cells(ReportDocument report)
        {
            yield return ["DVLD | "+report.Title];
            yield return ["Period",report.Period];
            yield return ["Generated",Timestamp(report)];
            yield return Headers;
            foreach (var row in report.Rows)
                yield return [row.Category,row.Outcome,row.Currency,row.Quantity,row.Fees];
            yield return ["Total records","","",report.Total];
            foreach (var row in report.CurrencyTotals)
                yield return [row.Category,"",row.Currency,null,row.Fees];
        }

        private static string Invariant(object value)=>Convert.ToString(value,CultureInfo.InvariantCulture)??"";

        private static void Csv(Stream file,ReportDocument report)
        {
            using var writer=new StreamWriter(file,new UTF8Encoding(true),1024,leaveOpen:true);
            foreach (var row in Cells(report))
                writer.WriteLine(string.Join(",",Enumerable.Range(0,Headers.Length).Select(index=>CsvCell(index<row.Length?row[index]:null))));
        }

        private static string CsvCell(object value)
        {
            if (value is not string text) return Invariant(value);
            int first=0;
            while (first<text.Length && (char.IsWhiteSpace(text[first]) || char.IsControl(text[first]) || text[first]=='\uFEFF')) first++;
            if ((text.Length>0 && text[0] is '\t' or '\r' or '\n') ||
                (first<text.Length && "=+-@＝＋－＠".IndexOf(text[first])>=0)) text="'"+text;
            return "\""+text.Replace("\"","\"\"")+"\"";
        }

        private const string SheetNs="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static void Xlsx(Stream file,ReportDocument report)
        {
            using var package=new ZipArchive(file,ZipArchiveMode.Create,leaveOpen:true);
            Part(package,"[Content_Types].xml","""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="xml" ContentType="application/xml"/>
                  <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                  <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
                </Types>
                """);
            Part(package,"_rels/.rels","""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
                </Relationships>
                """);
            Part(package,"xl/workbook.xml","""
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                  <sheets><sheet name="Report" sheetId="1" r:id="rId1"/></sheets>
                </workbook>
                """);
            Part(package,"xl/_rels/workbook.xml.rels","""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
                </Relationships>
                """);
            using var sheet=package.CreateEntry("xl/worksheets/sheet1.xml").Open();
            using var writer=XmlWriter.Create(sheet,new XmlWriterSettings{Encoding=new UTF8Encoding(false)});
            writer.WriteStartElement("worksheet",SheetNs);
            writer.WriteStartElement("cols",SheetNs);
            double[] widths=[38,31,14,16,20];
            for (int i=0;i<widths.Length;i++)
            {
                writer.WriteStartElement("col",SheetNs);
                writer.WriteAttributeString("min",Invariant(i+1));
                writer.WriteAttributeString("max",Invariant(i+1));
                writer.WriteAttributeString("width",Invariant(widths[i]));
                writer.WriteAttributeString("customWidth","1");
                writer.WriteEndElement();
            }
            writer.WriteEndElement(); // cols
            writer.WriteStartElement("sheetData",SheetNs);
            int number=0;
            foreach (var row in Cells(report))
            {
                number++;
                writer.WriteStartElement("row",SheetNs);
                writer.WriteAttributeString("r",Invariant(number));
                for (int column=0;column<row.Length;column++)
                {
                    object value=row[column];
                    if (value==null) continue;
                    writer.WriteStartElement("c",SheetNs);
                    writer.WriteAttributeString("r",(char)('A'+column)+Invariant(number));
                    if (value is string text)
                    {
                        writer.WriteAttributeString("t","inlineStr");
                        writer.WriteStartElement("is",SheetNs);
                        writer.WriteStartElement("t",SheetNs);
                        writer.WriteAttributeString("xml","space","http://www.w3.org/XML/1998/namespace","preserve");
                        writer.WriteString(SafeXmlText(text));
                        writer.WriteEndElement();
                        writer.WriteEndElement();
                    }
                    else writer.WriteElementString("v",SheetNs,Invariant(value));
                    writer.WriteEndElement(); // c
                }
                writer.WriteEndElement(); // row
            }
            writer.WriteEndElement(); // sheetData
            writer.WriteStartElement("mergeCells",SheetNs);
            writer.WriteAttributeString("count","3");
            foreach (var range in new[] {"A1:E1","B2:E2","B3:E3"})
            {
                writer.WriteStartElement("mergeCell",SheetNs);
                writer.WriteAttributeString("ref",range);
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.WriteEndElement(); // worksheet
        }

        private static string SafeXmlText(string value)
        {
            var buffer=new StringBuilder(value.Length);
            for (int i=0;i<value.Length;i++)
            {
                char character=value[i];
                if (char.IsHighSurrogate(character) && i+1<value.Length && char.IsLowSurrogate(value[i+1]))
                {
                    buffer.Append(character);
                    buffer.Append(value[++i]);
                }
                else buffer.Append(XmlConvert.IsXmlChar(character)?character:'\uFFFD');
            }
            return buffer.ToString();
        }

        private static void Part(ZipArchive archive,string name,string text)
        {
            using var writer=new StreamWriter(archive.CreateEntry(name).Open(),new UTF8Encoding(false));
            writer.Write(text);
        }
    }
}
