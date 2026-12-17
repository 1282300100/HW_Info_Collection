using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace HW_info
{
    internal sealed class DisplayListForm : Form
    {
        private readonly DataGridView grid = new DataGridView();

        public DisplayListForm()
        {
            Text = "显示器资产列表";
            Size = new Size(820, 480);
            Font = new Font("微软雅黑", 10F);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.SizableToolWindow;

            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells;
            grid.BackgroundColor = SystemColors.ControlLight;
            grid.CellDoubleClick += (s, e) => EditSelected();
            Controls.Add(grid);

            var menu = new ContextMenuStrip();
            var add = new ToolStripMenuItem("新增显示器");
            add.Click += (s, e) => AddDisplay();
            var edit = new ToolStripMenuItem("修改记录");
            edit.Click += (s, e) => EditSelected();
            var delete = new ToolStripMenuItem("删除记录");
            delete.Click += (s, e) => DeleteSelected();
            menu.Items.Add(add);
            menu.Items.Add(edit);
            menu.Items.Add(delete);
            grid.ContextMenuStrip = menu;

            LoadDisplays();
        }

        private DisplayAsset Selected => grid.SelectedRows.Count > 0 ? grid.SelectedRows[0].DataBoundItem as DisplayAsset : null;

        private void LoadDisplays()
        {
            var items = Data1.Displays.Select(d => new
            {
                d.显示器编码后四位,
                d.使用人,
                d.位置,
                d.备注,
                创建时间 = d.创建时间.ToString("g"),
                更新时间 = d.更新时间.ToString("g")
            }).ToList();
            grid.DataSource = items;
            Text = $"显示器资产列表：{items.Count}";
        }

        private void AddDisplay()
        {
            using (var dialog = new ManualDisplayDialog())
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    Data1.SaveDisplay(dialog.Result);
                    LoadDisplays();
                }
            }
        }

        private void EditSelected()
        {
            var item = Selected;
            if (item == null) return;
            using (var dialog = new ManualDisplayDialog(item))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    Data1.SaveDisplay(dialog.Result);
                    LoadDisplays();
                }
            }
        }

        private void DeleteSelected()
        {
            var item = Selected;
            if (item == null) return;
            if (MessageBox.Show($"确定删除显示器资产 {item.显示器编码后四位}？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            if (Data1.DeleteDisplay(item)) LoadDisplays();
        }
    }
}
