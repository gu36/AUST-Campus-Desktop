using System;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class CampusForm : Form
{
    readonly string folder;
    readonly Portal portal;
    readonly ComboBox campus = Choice("合肥", "淮南"), network = Choice(), connection = Choice("Wi-Fi", "网线");
    readonly TextBox account = new TextBox(), password = new TextBox { UseSystemPasswordChar = true };
    readonly NumericUpDown seconds = new NumericUpDown { Minimum = 5, Maximum = 86400, Value = 600 };
    readonly Label status = new Label { AutoSize = true, MaximumSize = new Size(400, 0) };
    CancellationTokenSource monitoring;

    static ComboBox Choice(params string[] values) {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        box.Items.AddRange(values);
        if (values.Length > 0) box.SelectedIndex = 0;
        return box;
    }
    static void Field(TableLayoutPanel panel, int row, string label, Control input) {
        panel.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        input.Dock = DockStyle.Fill;
        panel.Controls.Add(input, 1, row);
    }
    public CampusForm(string folder, Portal portal) {
        this.folder = folder; this.portal = portal;
        Text = "安理校园网助手";
        Icon = Icon.ExtractAssociatedIcon(typeof(CampusForm).Assembly.Location);
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Font;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Padding = new Padding(16) };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 246));
        Controls.Add(panel);
        Field(panel, 0, "校区", campus); Field(panel, 1, "登录出口", network);
        Field(panel, 2, "连接方式", connection); Field(panel, 3, "校园网账号", account);
        Field(panel, 4, "校园网密码", password); Field(panel, 5, "检查间隔（秒）", seconds);
        campus.SelectedIndexChanged += delegate { UpdateNetworks(); };
        UpdateNetworks();
        var apply = new Button { Text = "保存并开始检查", Dock = DockStyle.Fill, AutoSize = true };
        apply.Click += delegate { Apply(); };
        panel.Controls.Add(apply, 1, 6);
        status.Margin = new Padding(3, 12, 3, 3);
        panel.Controls.Add(status, 0, 7); panel.SetColumnSpan(status, 2);
        status.Text = "首次使用请连接校园网，填写账号和密码。";
        Shown += delegate { LoadSaved(); };
        FormClosing += delegate { if (monitoring != null) monitoring.Cancel(); portal.Dispose(); };
    }
    void UpdateNetworks() {
        string previous = network.Text;
        network.Items.Clear(); network.Items.AddRange(Settings.Networks(campus.Text));
        network.SelectedIndex = Math.Max(0, network.Items.IndexOf(previous));
    }
    void LoadSaved() {
        try {
            var saved = Settings.Load(folder);
            if (saved == null) return;
            campus.SelectedItem = saved.Campus; network.SelectedItem = saved.Network;
            connection.SelectedItem = saved.Connection; account.Text = saved.Account;
            password.Text = saved.Password; seconds.Value = saved.Seconds;
            Monitor(saved);
        } catch (Exception) { status.Text = "读取本机设置失败。请重新填写并保存。"; }
    }
    void Apply() {
        var saved = new Settings { Campus = campus.Text, Network = network.Text, Connection = connection.Text,
            Account = account.Text.Trim(), Password = password.Text, Seconds = (int)seconds.Value };
        try { saved.Save(folder); }
        catch (InvalidDataException e) { status.Text = e.Message; return; }
        catch (Exception) { status.Text = "保存失败，请检查本机账户是否可写入应用数据目录。"; return; }
        Monitor(saved);
    }
    async void Monitor(Settings saved) {
        if (monitoring != null) monitoring.Cancel();
        using (var loop = new CancellationTokenSource()) {
            monitoring = loop;
            try {
                while (!loop.IsCancellationRequested) {
                    status.Text = "正在检查校园网认证状态……";
                    string message;
                    try { message = await portal.Check(saved, loop.Token); }
                    catch (OperationCanceledException) { loop.Token.ThrowIfCancellationRequested(); message = "连接超时，请检查校园网"; }
                    catch (HttpRequestException) { message = "认证服务器不可达，请检查校区和网络"; }
                    catch (Exception) { message = "暂时无法检测，请检查校园网连接"; }
                    loop.Token.ThrowIfCancellationRequested();
                    DateTime due = DateTime.UtcNow.AddSeconds(saved.Seconds);
                    while (DateTime.UtcNow < due) {
                        int left = (int)Math.Ceiling((due - DateTime.UtcNow).TotalSeconds);
                        status.Text = message + "。下次检查还有 " + left + " 秒。";
                        await Task.Delay(1000, loop.Token);
                    }
                }
            } catch (OperationCanceledException) { }
            finally { if (monitoring == loop) monitoring = null; }
        }
    }
}
