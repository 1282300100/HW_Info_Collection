using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HW_info
{
    internal sealed class RecordEditDialog : Form
    {
        private readonly MyData original;
        private readonly TextBox[] fields;
        private readonly string[] names = { "姓名", "位置", "显示器编码后四位", "主机编码后四位", "备注" };
        public MyData Result { get; private set; }

        public RecordEditDialog(MyData source)
        {
            original = source;
            Text = "编辑设备记录";
            Width = 460;
            Height = 320;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            var table = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 2, RowCount = 6 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields = new TextBox[5];
            var values = new[] { source.姓名, source.位置, source.显示器编码后四位, source.主机编码后四位, source.备注 };
            for (int i = 0; i < names.Length; i++)
            {
                table.Controls.Add(new Label { Text = names[i] + "：", AutoSize = true, Anchor = AnchorStyles.Left }, 0, i);
                fields[i] = new TextBox { Text = values[i] ?? string.Empty, Dock = DockStyle.Fill };
                fields[i].MaxLength = i >= 2 && i <= 3 ? 4 : i == 4 ? 200 : 0;
                table.Controls.Add(fields[i], 1, i);
            }
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var ok = new Button { Text = "保存", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel };
            ok.Click += (s, e) =>
            {
                Result = Clone(original);
                Result.姓名 = fields[0].Text.Trim();
                Result.位置 = fields[1].Text.Trim();
                Result.显示器编码后四位 = fields[2].Text.Trim();
                Result.主机编码后四位 = fields[3].Text.Trim();
                Result.备注 = fields[4].Text.Trim();
            };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);
            table.Controls.Add(buttons, 0, 5);
            table.SetColumnSpan(buttons, 2);
            Controls.Add(table);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static MyData Clone(MyData value)
        {
            return XmlConvert.Deserialize<MyData>(value.ToXml());
        }
    }
}
