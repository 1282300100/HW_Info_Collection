using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HW_info
{
    public partial class Form1Cli : Form
    {

        public Form1Cli(string ip, bool app)
        {
            this.ip = ip; this.app = app;
            InitializeComponent();
            Application.ThreadException += (o, e) => MessageBox.Show(e.Exception.Message, Text);
        }

        readonly string ip;
        readonly bool app;
        readonly int port = NetSvr.Port;
        MyData data;
        readonly Timer draftTimer = new Timer { Interval = 2000 };
        readonly Timer closeTimer = new Timer { Interval = 1000 };
        int closeCountdown;
        string DraftFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HW-info", "client-draft.xml");
        string Names => textBox2.Text.Trim();
        string Addr => textBox3.Text.Trim();
        string MonitorCode => textBox4.Text.Trim();
        string HostCode => textBox5.Text.Trim();
        string Comment => textBox6.Text.Trim();

        private void Form1Cli_Shown(object sender, EventArgs e)
        {
            Text = "HW_info 客户端 v2.0";
            button1.Enabled = false;
            data = MyData.Get(app);
            textBox1.Text = data.ToString();
            LoadDraft();
            button1.Enabled = !string.IsNullOrWhiteSpace(Names) && !string.IsNullOrWhiteSpace(Addr);
            textBox2.TextChanged += TextBox2_TextChanged;
            textBox3.TextChanged += TextBox2_TextChanged;
            textBox4.TextChanged += TextBox2_TextChanged;
            textBox5.TextChanged += TextBox2_TextChanged;
            textBox6.TextChanged += TextBox2_TextChanged;
            draftTimer.Tick += DraftTimer_Tick;
            closeTimer.Tick += CloseTimer_Tick;
            draftTimer.Start();
            textBox2.Focus();
            new ToolTip().SetToolTip(button1, ip); //提示服务端IP
        }

        private void DraftTimer_Tick(object sender, EventArgs e)
        {
            SaveDraft();
        }

        private void SaveDraft()
        {
            if (data == null) return;
            try
            {
                var draft = new MyData
                {
                    姓名 = Names,
                    位置 = Addr,
                    显示器编码后四位 = MonitorCode,
                    主机编码后四位 = HostCode,
                    备注 = Comment
                };
                var directory = Path.GetDirectoryName(DraftFile);
                if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(DraftFile, draft.ToXml(), Encoding.UTF8);
            }
            catch (IOException) { }
        }

        private void LoadDraft()
        {
            try
            {
                if (!File.Exists(DraftFile)) return;
                var draft = XmlConvert.Deserialize<MyData>(File.ReadAllText(DraftFile, Encoding.UTF8));
                if (draft == null) return;
                textBox2.Text = draft.姓名;
                textBox3.Text = draft.位置;
                textBox4.Text = draft.显示器编码后四位;
                textBox5.Text = draft.主机编码后四位;
                textBox6.Text = draft.备注;
            }
            catch (Exception) { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            SaveDraft();
            draftTimer.Stop();
            draftTimer.Dispose();
            closeTimer.Stop();
            closeTimer.Dispose();
            base.OnFormClosing(e);
        }

        private void Button1_Click(object sender, EventArgs e)
        {
            data.Set(Names, Addr, MonitorCode, HostCode, Comment);
            var result = NetCli.Submit(data, ip, port, false);
            if (result != null && result.Status == SubmitStatus.OwnerChanged.ToString())
            {
                var message = $"该设备当前绑定给“{result.CurrentOwner}”，本次提交人为“{result.NewOwner}”。\r\n是否确认更换使用人？";
                if (MessageBox.Show(message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    result = NetCli.Submit(data, ip, port, true);
                }
                else
                {
                    result = new SubmitResult { Status = "Cancelled", Message = "已取消换人绑定。" };
                }
            }

            var success = result != null && (result.Status == SubmitStatus.NewDevice.ToString() || result.Status == SubmitStatus.Updated.ToString() || result.Status == SubmitStatus.Rebound.ToString());
            if (success)
            {
                try { if (File.Exists(DraftFile)) File.Delete(DraftFile); } catch (IOException) { }
                if (MessageBox.Show("服务器已确认提交成功。是否安装 Zabbix Agent？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    TryStartZabbixInstaller();
                }
            }

            closeCountdown = 3;
            button1.Enabled = false;
            button1.Text = (success ? "成功" : result?.Status == "Cancelled" ? "已取消" : "失败") + $"，{closeCountdown}秒后关闭";
            closeTimer.Start();
        }

        private void InstallZabbixButton_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Names))
            {
                MessageBox.Show("请先填写姓名。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                textBox2.Focus();
                return;
            }

            TryStartZabbixInstaller();
        }

        private void TryStartZabbixInstaller()
        {
            try
            {
                var mac = GetZabbixMac();
                if (string.IsNullOrWhiteSpace(mac))
                {
                    MessageBox.Show("未找到有效 MAC 地址，无法配置 Zabbix 主机名。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                const string resourceName = "HW_info.install_zabbix_agent2.ps1";
                var assembly = Assembly.GetExecutingAssembly();
                using (var resource = assembly.GetManifestResourceStream(resourceName))
                {
                    if (resource == null) throw new InvalidOperationException("找不到内置 Zabbix 安装脚本。");
                    var scriptPath = Path.Combine(Path.GetTempPath(), "HW-info-install-zabbix-agent2.ps1");
                    using (var reader = new StreamReader(resource, Encoding.UTF8))
                    {
                        File.WriteAllText(scriptPath, reader.ReadToEnd(), new UTF8Encoding(true));
                    }

                    var hostnameBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(Names));
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-NoProfile -ExecutionPolicy Bypass -NoExit -File \"{scriptPath}\" -MacAddressBase64 \"{Convert.ToBase64String(Encoding.UTF8.GetBytes(mac))}\" -OwnerBase64 \"{hostnameBase64}\" -LocationBase64 \"{Convert.ToBase64String(Encoding.UTF8.GetBytes(Addr))}\"",
                        UseShellExecute = true,
                        Verb = "runas",
                        WorkingDirectory = Path.GetTempPath()
                    };
                    Process.Start(startInfo);
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                MessageBox.Show("已取消 Zabbix Agent 安装。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法启动 Zabbix Agent 安装：" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string GetZabbixMac()
        {
            return (data?.MAC地址 ?? string.Empty)
                .Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => new string(value.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant())
                .FirstOrDefault(value => value.Length == 12);
        }

        private void CloseTimer_Tick(object sender, EventArgs e)
        {
            closeCountdown--;
            if (closeCountdown <= 0)
            {
                closeTimer.Stop();
                Close();
                return;
            }

            button1.Text = $"{button1.Text.Substring(0, 2)}，{closeCountdown}秒后关闭";
        }

        private void TextBox2_TextChanged(object sender, EventArgs e)
        {
            button1.Enabled = !string.IsNullOrWhiteSpace(Names) && !string.IsNullOrWhiteSpace(Addr);
        }
    }
}
