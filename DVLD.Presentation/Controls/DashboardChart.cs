using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DVLD.Presentation.Controls
{
    internal sealed class DashboardChart : Control
    {
        private readonly string title;
        private readonly string subtitle;
        private readonly string[] labels;
        private readonly int[][] series;
        private readonly string empty;
        private readonly string[] keys;
        private static Color InternationalColor=>Theme.Dark?Color.FromArgb(100,226,189):Color.FromArgb(0,116,95);

        public DashboardChart(string title,string subtitle,string[] labels,int[][] series,string empty,string[] keys=null)
        {
            this.title=title;
            this.subtitle=subtitle;
            this.labels=labels;
            this.series=series;
            this.empty=empty;
            this.keys=keys;
            DoubleBuffered=true;
            Dock=DockStyle.Fill;
            BackColor=Theme.Surface;
            Margin=new Padding(0,0,8,8);
            AccessibleRole=AccessibleRole.Chart;
            AccessibleName=title;
            AccessibleDescription=subtitle+". "+(keys==null?"":string.Join(", ",keys)+". ")+string.Join("; ",labels.Select((label,index)=>
                label+" "+string.Join(" / ",series.Select(values=>values[index]))));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int Scale(int value)=>value*DeviceDpi/96;
            var bounds=ClientRectangle;
            if (bounds.Width<Scale(110)||bounds.Height<Scale(125)) return;
            var g=e.Graphics;
            TextRenderer.DrawText(g,title,Theme.SubheadingFont,new Point(Scale(11),Scale(7)),Theme.Ink);
            if (keys==null)
                TextRenderer.DrawText(g,subtitle,Theme.SmallFont,new Rectangle(Scale(11),Scale(30),bounds.Width-Scale(18),Scale(27)),
                    Theme.Muted,TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
            else
            {
                int x=Scale(12);
                var colors=new[]{Theme.Accent,InternationalColor};
                for (int i=0;i<keys.Length;i++)
                {
                    using var swatch=new SolidBrush(colors[i]);
                    g.FillRectangle(swatch,x,Scale(34),Scale(8),Scale(8));
                    x+=Scale(10);
                    TextRenderer.DrawText(g,keys[i],Theme.SmallFont,new Point(x,Scale(30)),Theme.Muted);
                    x+=TextRenderer.MeasureText(g,keys[i],Theme.SmallFont).Width+Scale(8);
                }
            }
            if (series.All(row=>row.All(value=>value==0)))
            {
                TextRenderer.DrawText(g,empty,Theme.SmallFont,new Rectangle(Scale(12),Scale(65),bounds.Width-Scale(24),bounds.Height-Scale(72)),
                    Theme.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak);
                return;
            }
            int maximum=series.Max(row=>row.Max());
            int graphTop=Scale(62), baseline=bounds.Height-Scale(32);
            int graphLeft=Scale(8), graphWidth=bounds.Width-Scale(16);
            using var guide=new Pen(Theme.Line);
            for (int level=0;level<=2;level++)
            {
                int y=baseline-(baseline-graphTop)*level/2;
                g.DrawLine(guide,graphLeft,y,graphLeft+graphWidth,y);
            }
            using var first=new SolidBrush(Theme.Accent);
            using var second=new SolidBrush(InternationalColor);
            int itemWidth=graphWidth/labels.Length;
            for (int index=0;index<labels.Length;index++)
            {
                int start=graphLeft+index*itemWidth;
                int width=Math.Max(2,Math.Min(Scale(32),(itemWidth-Scale(6))/series.Length));
                for (int group=0;group<series.Length;group++)
                {
                    int value=series[group][index];
                    if (value==0) continue;
                    int bar=(int)Math.Max(1,(baseline-graphTop)*(double)value/maximum);
                    int x=start+(itemWidth-width*series.Length)/2+group*width;
                    g.FillRectangle(group==0?first:second,x,baseline-bar,Math.Max(1,width-2),bar);
                    TextRenderer.DrawText(g,value.ToString(),Theme.SmallFont,new Rectangle(x-2,baseline-bar-Scale(15),width+4,Scale(16)),
                        Theme.Ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis);
                }
                TextRenderer.DrawText(g,labels[index],Theme.SmallFont,new Rectangle(start,baseline+Scale(5),itemWidth,Scale(21)),Theme.Muted,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPadding);
            }
        }
    }

    internal sealed class DashboardCharts : UserControl
    {
        private readonly DashboardChart[] charts;
        private readonly TableLayoutPanel layout=Theme.Table();
        private int columns;

        public DashboardCharts(params DashboardChart[] charts)
        {
            this.charts=charts;
            Dock=DockStyle.Top;
            Controls.Add(layout);
            Reflow();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (charts!=null) Reflow();
        }

        private void Reflow()
        {
            int desired=Math.Min(charts.Length,Math.Max(1,Width/(185*DeviceDpi/96)));
            if (desired==columns) return;
            columns=desired;
            int rows=(charts.Length+columns-1)/columns;
            Height=rows*190*DeviceDpi/96;
            layout.SuspendLayout();
            layout.Controls.Clear();
            layout.ColumnStyles.Clear();
            layout.RowStyles.Clear();
            layout.ColumnCount=columns;
            layout.RowCount=rows;
            for(int i=0;i<columns;i++) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns));
            for(int i=0;i<rows;i++) layout.RowStyles.Add(new RowStyle(SizeType.Percent,100f/rows));
            for(int i=0;i<charts.Length;i++) layout.Controls.Add(charts[i],i%columns,i/columns);
            layout.ResumeLayout();
        }
    }
}
