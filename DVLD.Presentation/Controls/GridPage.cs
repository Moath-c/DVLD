using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DVLD.Business;

namespace DVLD.Presentation.Controls
{
    internal interface IProtectedGridPage
    {
        Action AuthorizeRead { get; set; }
    }
    internal sealed class GridPage<T> : UserControl, IProtectedGridPage where T : class
    {
        private readonly Func<IEnumerable<T>> source;
        private readonly Func<T, string> searchableText;
        private readonly Func<T, string> filterBy;
        private readonly TextBox search;
        private readonly ComboBox filter;
        private readonly Label count;
        private readonly Func<PageRequest,RecordPage<T>> pagedSource;
        private readonly Button previousPage;
        private readonly Button nextPage;
        private readonly ComboBox pageSize;
        private readonly Timer searchDelay;
        private int pageNumber=1;
        private int sortColumn=-1;
        private bool sortDescending;
        private readonly FlowLayoutPanel actions;
        private readonly FlowLayoutPanel rowActions;
        public Action AuthorizeRead { get; set; }
        private readonly RecordGrid<T> records;

        public GridPage(Func<IEnumerable<T>> source, GridColumn<T>[] columns, Func<T, string> searchableText,
            string searchHint = "Search records", Func<T, string> filterBy = null, string[] filters = null, string description = null,
            Func<PageRequest,RecordPage<T>> pagedSource=null,bool descending=false)
        {
            this.source = source;
            this.searchableText = searchableText;
            this.filterBy = filterBy;
            this.pagedSource=pagedSource;
            sortDescending=descending;
            Dock = DockStyle.Fill;
            BackColor = Theme.Canvas;
            Font = Theme.BodyFont;

            var layout = Theme.Table();
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            actions = Theme.Flow();
            if (!string.IsNullOrEmpty(description))
            {
                var caption = Theme.Label(description, Theme.BodyFont, Theme.Muted);
                caption.Margin = new Padding(0, 8, 16, 8);
                actions.Controls.Add(caption);
            }
            layout.Controls.Add(actions, 0, 0);
            var searchBar = Theme.Flow();
            searchBar.Margin = new Padding(0, 6, 0, 6);
            var searchGroup = Theme.Flow();
            searchGroup.WrapContents = false;
            searchGroup.Controls.Add(new Label { Text = "&Search", AutoSize = true, ForeColor = Theme.Ink, Margin = new Padding(0, 5, 8, 0) });
            search = new TextBox { Width = 176, MaxLength=160, AccessibleName = searchHint, Margin = new Padding(0, 3, 12, 6) };
            if (pagedSource==null) search.TextChanged+=(_,_)=>ResetPage();
            else
            {
                searchDelay=new Timer{Interval=220};
                searchDelay.Tick+=(_,_)=>ResetPage();
                Disposed+=(_,_)=>searchDelay.Dispose();
                search.TextChanged+=(_,_)=>{searchDelay.Stop(); searchDelay.Start();};
                search.KeyDown+=(_,args)=>
                {
                    if(args.KeyCode!=Keys.Enter) return;
                    args.SuppressKeyPress=true;
                    ResetPage();
                };
            }
            searchGroup.Controls.Add(search);
            searchBar.Controls.Add(searchGroup);
            if (filters != null)
            {
                var filterGroup = Theme.Flow();
                filterGroup.WrapContents = false;
                filterGroup.Controls.Add(new Label { Text = "&Filter", AutoSize = true, ForeColor = Theme.Ink, Margin = new Padding(0, 5, 8, 0) });
                filter = new ComboBox
                {
                    Width = 124, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Filter records",
                    Margin = new Padding(0, 3, 10, 6)
                };
                filter.Items.Add("All");
                filter.Items.AddRange(filters);
                filter.SelectedIndex = 0;
                filter.SelectedIndexChanged += (_, _) => ResetPage();
                filterGroup.Controls.Add(filter);
                searchBar.Controls.Add(filterGroup);
            }
            var clear = Theme.Button("Clear");
            clear.Click += (_, _) =>
            {
                search.Clear();
                if (filter != null)
                    filter.SelectedIndex = 0;
                search.Focus();
            };
            searchBar.Controls.Add(clear);
            layout.Controls.Add(searchBar, 0, 1);
            rowActions = Theme.Flow();
            rowActions.Margin = new Padding(0, 0, 0, 4);
            layout.Controls.Add(rowActions, 0, 2);
            records = new RecordGrid<T>(columns, "No records match the current view.");
            layout.Controls.Add(records, 0, 3);
            count = Theme.Label("", Theme.SmallFont, Theme.Muted);
            count.Margin = new Padding(0, 9, 0, 0);
            var footer=Theme.Flow();
            footer.Controls.Add(count);
            if (pagedSource!=null)
            {
                previousPage=Theme.Button("&Previous");
                nextPage=Theme.Button("&Next");
                previousPage.Click+=(_,_)=>{pageNumber--; RefreshRecords();};
                nextPage.Click+=(_,_)=>{pageNumber++; RefreshRecords();};
                pageSize=new ComboBox{AccessibleName="Page size",DropDownStyle=ComboBoxStyle.DropDownList,Width=118};
                pageSize.Items.AddRange(["10 rows","25 rows","50 rows","100 rows"]);
                pageSize.SelectedIndex=1;
                pageSize.SelectedIndexChanged+=(_,_)=>ResetPage();
                footer.Controls.AddRange([previousPage,nextPage,pageSize]);
                records.EnableServerSorting();
                records.SortRequested+=index=>
                {
                    sortDescending=sortColumn==index && !sortDescending;
                    sortColumn=index;
                    ResetPage();
                };
            }
            layout.Controls.Add(footer, 0, 4);
            Controls.Add(layout);
            RefreshRecords();
        }

        public void AddAction(string text, Action action, bool primary = false)
        {
            var button = Theme.Button(text, primary);
            button.Click += (_, _) =>
            {
                AuthorizeRead?.Invoke();
                action();
            };
            actions.Controls.Add(button);
        }

        public void AddRowAction(string text, Action<T> action, bool openByDefault = false)
        {
            var button = Theme.Button(text);
            button.Click += (_, _) => WithSelection(action);
            rowActions.Controls.Add(button);
            if (openByDefault)
                records.RowOpened += (_, _) => WithSelection(action);
        }

        private void WithSelection(Action<T> action)
        {
            AuthorizeRead?.Invoke();
            if (records.Selected is T selected)
                action(selected);
            else
                EditDialog.ShowMessage(FindForm(), "Select a record", "Select a row to continue.");
        }

        public void RefreshRecords()
        {
            searchDelay?.Stop();
            AuthorizeRead?.Invoke();
            if (pagedSource!=null)
            {
                int size=new[]{10,25,50,100}[pageSize.SelectedIndex];
                string filterValue=filter?.SelectedIndex>0 ? Convert.ToString(filter.SelectedItem):null;
                var result=pagedSource(new PageRequest(search.Text.Trim(),pageNumber,size,sortColumn,sortDescending,filterValue));
                if (result.Rows.Count==0 && pageNumber>1)
                {
                    pageNumber=1;
                    result=pagedSource(new PageRequest(search.Text.Trim(),pageNumber,size,sortColumn,sortDescending,filterValue));
                }
                records.SetRows(result.Rows);
                records.ShowSort(sortColumn,sortDescending);
                long first=(long)(pageNumber-1)*size+1;
                long last=first+result.Rows.Count-1;
                count.Text=result.Total==0?"0 records":$"{first:N0}–{last:N0} of {result.Total:N0}";
                previousPage.Enabled=pageNumber>1;
                nextPage.Enabled=last<result.Total;
                return;
            }
            var results = source().Where(item =>
                searchableText(item).IndexOf(search.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0 &&
                (filter == null || filter.SelectedIndex <= 0 || filterBy(item) == Convert.ToString(filter.SelectedItem))).ToArray();
            records.SetRows(results);
            count.Text = results.Length == 1 ? "1 record" : $"{results.Length:N0} records";
        }

        private void ResetPage()
        {
            pageNumber=1;
            RefreshRecords();
        }
    }
}
