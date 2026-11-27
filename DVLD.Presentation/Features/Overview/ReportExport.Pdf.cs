using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DVLD.Business;

namespace DVLD.Presentation
{
    internal static partial class ReportExport
    {
        private const int Width=1224;
        private const int Height=1584;
        private const int RowsPerPage=37;

        // ISO PDF objects wrap each GDI+ page as a JPEG XObject. This keeps Windows font
        // rendering (including Unicode catalog names) and avoids a runtime PDF dependency.
        private static void Pdf(Stream output,ReportDocument report)
        {
            object[][] lines=Cells(report).Skip(4).ToArray();
            int pages=Math.Max(1,(lines.Length+RowsPerPage-1)/RowsPerPage);
            var offsets=new List<long>{0};
            void Bytes(string value)
            {
                byte[] ascii=Encoding.ASCII.GetBytes(value);
                output.Write(ascii,0,ascii.Length);
            }
            void Begin(int number)
            {
                offsets.Add(output.Position);
                Bytes(number.ToString(CultureInfo.InvariantCulture)+" 0 obj\n");
            }
            void Object(int number,string body)
            {
                Begin(number);
                Bytes(body+"\nendobj\n");
            }
            void StreamObject(int number,string properties,byte[] data)
            {
                Begin(number);
                Bytes("<< "+properties+" /Length "+data.Length.ToString(CultureInfo.InvariantCulture)+" >>\nstream\n");
                output.Write(data,0,data.Length);
                Bytes("\nendstream\nendobj\n");
            }

            Bytes("%PDF-1.4\n");
            output.Write([37,226,227,207,211,10],0,6);
            Object(1,"<< /Type /Catalog /Pages 2 0 R >>");
            Object(2,$"<< /Type /Pages /Count {pages} /Kids [ "+string.Join(" ",Enumerable.Range(0,pages).Select(i=>$"{3+i*3} 0 R"))+" ] >>");
            for (int page=0;page<pages;page++)
            {
                int id=3+page*3;
                byte[] image=RenderPage(report,lines.Skip(page*RowsPerPage).Take(RowsPerPage).ToArray(),page+1,pages);
                Object(id,$"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << /Im1 {id+2} 0 R >> >> /Contents {id+1} 0 R >>");
                StreamObject(id+1,"",Encoding.ASCII.GetBytes("q 612 0 0 792 0 0 cm /Im1 Do Q\n"));
                StreamObject(id+2,$"/Type /XObject /Subtype /Image /Width {Width} /Height {Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode",image);
            }
            long index=output.Position;
            Bytes($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
            foreach (long offset in offsets.Skip(1))
                Bytes(offset.ToString("0000000000",CultureInfo.InvariantCulture)+" 00000 n \n");
            Bytes($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{index.ToString(CultureInfo.InvariantCulture)}\n%%EOF\n");
        }

        private static byte[] RenderPage(ReportDocument report,object[][] rows,int page,int pages)
        {
            using var bitmap=new Bitmap(Width,Height,PixelFormat.Format24bppRgb);
            using var drawing=Graphics.FromImage(bitmap);
            using var title=new Font("Segoe UI",38,FontStyle.Bold,GraphicsUnit.Pixel);
            using var ordinary=new Font("Segoe UI",21,FontStyle.Regular,GraphicsUnit.Pixel);
            using var bold=new Font("Segoe UI",21,FontStyle.Bold,GraphicsUnit.Pixel);
            using var navy=new SolidBrush(Color.FromArgb(17,29,50));
            using var blue=new SolidBrush(Color.FromArgb(227,236,251));
            using var alternate=new SolidBrush(Color.FromArgb(246,249,253));
            using var trim=new StringFormat(StringFormatFlags.NoWrap){Trimming=StringTrimming.EllipsisCharacter};
            drawing.Clear(Color.White);
            drawing.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            drawing.DrawString("DVLD | "+report.Title,title,navy,56,48);
            drawing.DrawString("Period: "+report.Period,ordinary,navy,56,102);
            drawing.DrawString("Generated: "+Timestamp(report),ordinary,navy,56,132);
            drawing.DrawString($"Total records: {report.Total.ToString(CultureInfo.InvariantCulture)}",ordinary,navy,56,161);
            int[] widths=[340,269,120,127,244];
            int y=205;
            drawing.FillRectangle(blue,56,y,1100,32);
            DrawRow(Headers,bold,y);
            y+=32;
            for(int i=0;i<rows.Length;i++)
            {
                if (i%2==0) drawing.FillRectangle(alternate,56,y,1100,32);
                DrawRow(rows[i],ordinary,y);
                y+=32;
            }
            drawing.DrawString($"Page {page} of {pages}",ordinary,navy,56,1510);
            using var image=new MemoryStream();
            bitmap.Save(image,ImageFormat.Jpeg);
            return image.ToArray();

            void DrawRow(object[] values,Font font,int top)
            {
                int left=61;
                for(int i=0;i<values.Length;i++)
                {
                    drawing.DrawString(Invariant(values[i]),font,navy,new RectangleF(left,top+2,widths[i]-10,30),trim);
                    left+=widths[i];
                }
            }
        }
    }
}
