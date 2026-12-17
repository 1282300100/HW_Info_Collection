using System;
using System.Drawing;
using System.Windows.Forms;

namespace HW_info
{
    internal sealed class ManualDisplayDialog : Form
    {
        private readonly TextBox codeBox;
        private readonly TextBox ownerBox;
        private readonly TextBox locationBox;
        private readonly TextBox noteBox;

        public DisplayAsset Result { get; private set; }

        public ManualDisplayDialog(DisplayAsset source = null)
        {
            Text = source == null ? "手工登记显示器资产" : "修改显示器资产";
            Width = 460;
            Height = 300;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = new Font("微软雅黑", 9F);

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 6 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            codeBox = AddRow(table, 0, "显示器编码后四位：", source?.显示器编码后四位, 4);
            ownerBox = AddRow(table, 1, "使用人：", source?.使用人, 20);
            locationBox = AddRow(table, 2, "位置：", source?.位置, 20);
            noteBox = AddRow(table, 3, "备注：", source?.备注, 200);

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var ok = new Button { Text = "保存", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
            ok.Click += (s, e) =>
            {
                var code = codeBox.Text.Trim().ToUpperInvariant();
                var owner = ownerBox.Text.Trim();
                if (string.IsNullOrWhiteSpace(code))
                {
                    MessageBox.Show("请填写显示器编码后四位。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    DialogResult = DialogResult.None;
                    codeBox.Focus();
                    return;
                }
                if (string.IsNullOrWhiteSpace(owner))
                {
                    MessageBox.Show("请填写使用人。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    DialogResult = DialogResult.None;
                    ownerBox.Focus();
                    return;
                }
                Result = new DisplayAsset
                {
                    显示器编码后四位 = code,
                    使用人 = owner,
                    位置 = locationBox.Text.Trim(),
                    备注 = noteBox.Text.Trim()
                };
            };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);
            table.Controls.Add(buttons, 0, 5);
            table.SetColumnSpan(buttons, 2);
            Controls.Add(table);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static TextBox AddRow(TableLayoutPanel table, int row, string label, string value, int maxLength)
        {
            table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
            var box = new TextBox { Text = value ?? string.Empty, Dock = DockStyle.Fill, MaxLength = maxLength };
            table.Controls.Add(box, 1, row);
            return box;
        }
    }
}
