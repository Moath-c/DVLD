using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DVLD.Presentation.Controls
{
    internal sealed class GridColumn<T>(string title, Func<T, object> read, int weight = 100, bool status = false)
    {
        public string Title { get; } = title;
        public Func<T, object> Read { get; } = read;
        public int Weight { get; } = weight;
        public bool Status { get; } = status;
    }

    internal sealed class RecordGrid<T> : UserControl where T : class
    {
        private readonly DataGridView grid;
        private readonly Label empty;
        public event EventHandler RowOpened;
        public event Action<int> SortRequested;
        public T Selected => grid.CurrentRow?.Tag as T;
        public void EnableServerSorting()
        {
            var headerStyle = grid.ColumnHeadersDefaultCellStyle;
            int glyphRoom = 32 * grid.DeviceDpi / 96;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.SortMode=DataGridViewColumnSortMode.Programmatic;
                int captionWidth = TextRenderer.MeasureText(column.HeaderText,headerStyle.Font).Width;
                column.MinimumWidth=Math.Max(column.MinimumWidth,captionWidth+headerStyle.Padding.Horizontal+glyphRoom);
            }
            grid.ColumnHeaderMouseClick += (_,args)=>SortRequested?.Invoke(args.ColumnIndex);
        }
        public void ShowSort(int column,bool descending)
        {
            foreach (DataGridViewColumn item in grid.Columns)
                item.HeaderCell.SortGlyphDirection=item.Index==column
                    ? (descending ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
        }

        public RecordGrid(IReadOnlyList<GridColumn<T>> columns, string emptyMessage)
        {
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
            Padding = new Padding(1);
            BackColor = Theme.Line;
            grid = new DataGridView
            {
                Dock = DockStyle.Fill, BackgroundColor = Theme.Surface, BorderStyle = BorderStyle.None,
                ReadOnly = true, MultiSelect = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders,
                EnableHeadersVisualStyles = false, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                GridColor = Theme.Line, AccessibleName = "Records",
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Theme.Header, ForeColor = Theme.Ink, Font = Theme.BoldFont, Padding = new Padding(8, 8, 6, 8),
                    SelectionBackColor = Theme.Header, SelectionForeColor = Theme.Ink
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Theme.Surface, ForeColor = Theme.Ink, Font = Theme.BodyFont, Padding = new Padding(8, 5, 6, 5),
                    SelectionBackColor = Theme.Selection, SelectionForeColor = Theme.Ink
                },
                AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Theme.Alternate }
            };
            foreach (var column in columns)
            {
                var gridColumn = new DataGridViewTextBoxColumn
                {
                    HeaderText = column.Title, SortMode = DataGridViewColumnSortMode.Automatic,
                    MinimumWidth = Math.Max(Math.Min(160, column.Weight + 22), TextRenderer.MeasureText(column.Title, Theme.BoldFont).Width + 32),
                    FillWeight = column.Weight
                };
                grid.Columns.Add(gridColumn);
            }
            grid.CellFormatting += (_, args) =>
            {
                if (args.RowIndex < 0 || args.ColumnIndex < 0 || !columns[args.ColumnIndex].Status)
                    return;
                var colors = Theme.Status(Convert.ToString(args.Value));
                args.CellStyle.BackColor = colors.Background;
                args.CellStyle.ForeColor = colors.Text;
                args.CellStyle.Font = Theme.BoldFont;
            };
            grid.CellDoubleClick += (_, args) =>
            {
                if (args.RowIndex >= 0)
                    RowOpened?.Invoke(this, EventArgs.Empty);
            };
            grid.KeyDown += (_, args) =>
            {
                if (args.KeyCode == Keys.Enter && Selected != null)
                {
                    args.Handled = true;
                    args.SuppressKeyPress = true;
                    RowOpened?.Invoke(this, EventArgs.Empty);
                }
            };
            Columns = columns;
            empty = Theme.Label(emptyMessage, Theme.BodyFont, Theme.Muted);
            empty.Dock = DockStyle.Fill;
            empty.TextAlign = ContentAlignment.MiddleCenter;
            empty.AutoSize = false;
            empty.BackColor = Theme.Surface;
            Controls.Add(empty);
            Controls.Add(grid);
        }

        private IReadOnlyList<GridColumn<T>> Columns { get; }

        public void SetRows(IEnumerable<T> records)
        {
            var prior = Selected;
            grid.SuspendLayout();
            grid.Rows.Clear();
            DataGridViewRow matching = null;
            foreach (var record in records)
            {
                int index = grid.Rows.Add(Columns.Select(column => column.Read(record)).ToArray());
                var row = grid.Rows[index];
                row.Tag = record;
                if (ReferenceEquals(record, prior))
                    matching = row;
            }

            if (matching != null)
                grid.CurrentCell = matching.Cells[0];

            grid.Visible = grid.Rows.Count != 0;
            empty.Visible = grid.Rows.Count == 0;
            grid.ResumeLayout();
        }
    }
}
