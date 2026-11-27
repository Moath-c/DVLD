using System.Drawing;
using System.Windows.Forms;

namespace DVLD.Presentation.Controls
{
    internal sealed class MetricCards : UserControl
    {
        private readonly TableLayoutPanel layout=Theme.Table();
        private readonly Control[] cards;
        private readonly int maxColumns;
        private int shownColumns;

        public MetricCards(int columns, params (string Label, int Value, string Description)[] values)
        {
            maxColumns=columns;
            cards=new Control[values.Length];
            Dock = DockStyle.Top;
            Margin = new Padding(0, 0, 0, 5);
            for (int index = 0; index < values.Length; index++)
            {
                var (label, value, description) = values[index];
                var card = Theme.Table(2);
                card.BackColor = Theme.Surface;
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 4));
                card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var stripe = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Theme.Accent };
                card.Controls.Add(stripe, 0, 0);
                var labels = Theme.Table();
                labels.Padding = new Padding(11, 7, 6, 6);
                labels.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                labels.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                labels.Controls.Add(Theme.Label(label, Theme.BoldFont, Theme.Muted), 0, 0);
                var number = Theme.Label(value.ToString("N0"),Theme.CompactHeadingFont);
                number.Margin = Padding.Empty;
                labels.Controls.Add(number, 0, 1);
                labels.Controls.Add(Theme.Label(description, Theme.SmallFont, Theme.Muted), 0, 2);
                card.Controls.Add(labels, 1, 0);
                cards[index]=card;
            }
            Controls.Add(layout);
            Reflow();
        }

        protected override void OnSizeChanged(System.EventArgs e)
        {
            base.OnSizeChanged(e);
            if (cards!=null) Reflow();
        }

        private void Reflow()
        {
            int columns=System.Math.Min(maxColumns,System.Math.Max(1,Width/(160*DeviceDpi/96)));
            if (columns==shownColumns) return;
            shownColumns=columns;
            int rows=(cards.Length+columns-1)/columns;
            Height=rows*111;
            layout.SuspendLayout();
            layout.Controls.Clear();
            layout.ColumnStyles.Clear();
            layout.RowStyles.Clear();
            layout.ColumnCount=columns;
            layout.RowCount=rows;
            for (int col=0;col<columns;col++)
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns));
            for (int row=0;row<rows;row++)
                layout.RowStyles.Add(new RowStyle(SizeType.Percent,100f/rows));
            for (int index=0;index<cards.Length;index++)
            {
                cards[index].Margin=new Padding(0,0,(index+1)%columns==0?0:10,10);
                layout.Controls.Add(cards[index],index%columns,index/columns);
            }
            layout.ResumeLayout();
        }
    }
}
