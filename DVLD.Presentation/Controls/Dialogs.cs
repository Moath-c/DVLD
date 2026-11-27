using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using DVLD.Business;

namespace DVLD.Presentation.Controls
{
    internal sealed class EditDialog : Form
    {
        private readonly TableLayoutPanel fields;
        private readonly ValidationLabel error;
        public Action SaveChanges { get; set; }
        public void ClearValidation() => error.Visible = false;

        public EditDialog(string title, string prompt, string saveLabel = "&Save", int height = 570, int width = 640, bool preferCancel = false)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.BodyFont;
            BackColor = Theme.Canvas;
            ForeColor = Theme.Ink;
            ClientSize = new Size(width, height);
            MinimumSize = new Size(Math.Min(width, 470), Math.Min(height, 350));
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;

            var layout = Theme.Table();
            layout.Padding = new Padding(22, 14, 22, 14);
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(Theme.Label(title, Theme.SubheadingFont), 0, 0);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0, 4, 0, 6) };
            fields = Theme.Table();
            fields.Dock = DockStyle.Top;
            fields.AutoSize = true;
            fields.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll.Controls.Add(fields);
            layout.Controls.Add(scroll, 0, 1);

            if (!string.IsNullOrWhiteSpace(prompt))
                AddContent(Theme.Label(prompt, Theme.BodyFont, Theme.Muted));
            error = new ValidationLabel();
            var footer = Theme.Table();
            footer.AutoSize = true;
            var buttons = Theme.Flow(FlowDirection.RightToLeft);
            var cancel = Theme.Button("&Cancel");
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(cancel);
            if (saveLabel != null)
            {
                var save = Theme.Button(saveLabel, true);
                save.Click += (_, _) => Submit();
                buttons.Controls.Add(save);
                AcceptButton = save;
            }
            else
            {
                cancel.Text = "&Close";
                AcceptButton = cancel;
            }
            CancelButton = cancel;
            footer.Controls.Add(error, 0, 0);
            footer.Controls.Add(buttons, 0, 1);
            layout.Controls.Add(footer, 0, 2);
            Controls.Add(layout);
            Load += (_, _) => Theme.FitToWorkingArea(this);
            Resize += (_, _) => error.MaximumSize = new Size(Math.Max(120, ClientSize.Width - layout.Padding.Horizontal), 0);
            if (preferCancel || saveLabel == null)
            {
                Shown += (_, _) =>
                {
                    cancel.Focus();
                    scroll.AutoScrollPosition = Point.Empty;
                };
            }
        }

        private void Submit()
        {
            try
            {
                SaveChanges?.Invoke();
                DialogResult = DialogResult.OK;
            }
            catch (BusinessException failure) when (failure is not SessionExpiredException)
            {
                error.ShowError(failure.Message);
            }
        }

        public void AddContent(Control control)
        {
            int row = fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            control.Dock = DockStyle.Top;
            if (control is Label label)
            {
                void WrapLabel(object sender, EventArgs args) =>
                    label.MaximumSize = new Size(Math.Max(120, fields.ClientSize.Width - label.Margin.Horizontal - 12), 0);
                fields.SizeChanged += WrapLabel;
                label.Disposed += (_, _) => fields.SizeChanged -= WrapLabel;
                WrapLabel(null, EventArgs.Empty);
            }
            fields.Controls.Add(control, 0, row);
        }

        public void AddField(string label, Control editor)
        {
            AddContent(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 5, 0, 3) });
            editor.Margin = new Padding(0, 0, 10, 8);
            if (string.IsNullOrEmpty(editor.AccessibleName))
                editor.AccessibleName = label.Replace("&", "");
            AddContent(editor);
        }

        internal static void AddAlignedField(TableLayoutPanel table, string label, Control editor, int column, int row)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 4, 0, 3) }, column, row);
            editor.Dock = DockStyle.Top;
            editor.Margin = new Padding(0, 0, 12, 7);
            if (string.IsNullOrEmpty(editor.AccessibleName))
                editor.AccessibleName = label.Replace("&", "");
            table.Controls.Add(editor, column, row + 1);
        }

        public TextBox TextField(string label, string value = "", bool multiline = false, bool password = false)
        {
            var input = new TextBox
            {
                Text = value,
                Multiline = multiline,
                UseSystemPasswordChar = password,
                Height = multiline ? 64 : 25,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                MaxLength = multiline ? 1200 : 160
            };
            AddField(label, input);
            return input;
        }

        public ComboBox Choice<T>(string label, IEnumerable<T> items, string displayMember = "", T current = default)
        {
            var input = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = displayMember };
            foreach (var item in items)
                input.Items.Add(item);
            if (current != null && input.Items.Contains(current))
                input.SelectedItem = current;
            else if (input.Items.Count > 0)
                input.SelectedIndex = 0;
            AddField(label, input);
            return input;
        }

        public NumericUpDown Number(string label, decimal value, decimal maximum, int minimum = 0, int decimals = 0)
        {
            var input = new NumericUpDown
            {
                Minimum = minimum,
                Maximum = maximum,
                DecimalPlaces = decimals,
                Value = value,
                ThousandsSeparator = true
            };
            AddField(label, input);
            return input;
        }

        public DateTimePicker Date(string label, DateTime value, bool includeTime = false)
        {
            var input = new DateTimePicker
            {
                Value = value,
                Format = DateTimePickerFormat.Custom,
                CustomFormat = includeTime ? "dd MMM yyyy  HH:mm" : "dd MMM yyyy"
            };
            AddField(label, input);
            return input;
        }

        public static string Required(TextBox field, string name)
        {
            var value = field.Text.Trim();
            if (value.Length > 0)
                return value;
            field.Focus();
            throw new BusinessException($"Enter {name}.");
        }

        public static T Select<T>(ComboBox input, string name)
        {
            if (input.SelectedItem is T item)
                return item;
            input.Focus();
            throw new BusinessException($"Select {name}.");
        }

        public void AddFacts(params (string Label, string Value)[] values)
        {
            var table = Theme.Table(2);
            table.AutoSize = true;
            table.BackColor = Theme.Surface;
            table.Padding = new Padding(12, 8, 12, 8);
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 67));
            for (int index = 0; index < values.Length; index++)
            {
                var (label, value) = values[index];
                var heading = Theme.Label(label, Theme.BoldFont, Theme.Muted);
                var detail = Theme.Label(string.IsNullOrWhiteSpace(value) ? "—" : value);
                heading.Dock = DockStyle.Top;
                detail.Dock = DockStyle.Top;
                heading.Margin = new Padding(0, 5, 8, 5);
                detail.Margin = new Padding(0, 5, 0, 5);
                detail.UseMnemonic = false;
                void WrapDetail(object sender, EventArgs args) =>
                    detail.MaximumSize = new Size(Math.Max(90, (int)(table.DisplayRectangle.Width * 0.67) - 10), 0);
                table.SizeChanged += WrapDetail;
                WrapDetail(null, EventArgs.Empty);
                table.Controls.Add(heading, 0, index);
                table.Controls.Add(detail, 1, index);
            }
            AddContent(table);
        }

        public static void ShowMessage(IWin32Window owner, string title, string message)
        {
            using var dialog = new EditDialog(title, message, null, 220, 520);
            dialog.ShowDialog(owner);
        }
    }

    internal sealed class ValidationLabel : Label
    {
        public ValidationLabel()
        {
            AutoSize = true;
            Font = Theme.BoldFont;
            ForeColor = Theme.Error;
            Visible = false;
        }

        public void ShowError(string message)
        {
            Text = message;
            Visible = true;
            AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
        }
    }
}
