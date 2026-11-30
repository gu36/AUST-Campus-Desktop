using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class Portal : IDisposable
{
    readonly HttpClient http;
    public Portal() : this(new HttpClientHandler {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false, UseDefaultCredentials = false
    }) {}
    internal Portal(HttpMessageHandler handler) {
        http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 65536 };
    }
    public void Dispose() { http.Dispose(); }

    static string FormData(Dictionary<string,string> fields) {
        var parts = new List<string>();
        foreach (var field in fields) parts.Add(Uri.EscapeDataString(field.Key) + "=" + Uri.EscapeDataString(field.Value));
        return String.Join("&", parts);
    }
    static string Account(Settings s) {
        switch (s.Network) {
            case "移动": return s.Account + (s.Campus == "淮南" ? "@cmcc" : "@hfcmcc");
            case "电信": return s.Account + "@aust";
            case "联通": return s.Account + "@unicom";
            case "教职工": return s.Account + "@jzg";
            default: return s.Account;
        }
    }
    static void LocalAdapter(string host, out string ip, out string mac) {
        using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp)) {
            socket.Connect(IPAddress.Parse(host), 801);
            ip = ((IPEndPoint)socket.LocalEndPoint).Address.ToString();
        }
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) {
            foreach (var address in nic.GetIPProperties().UnicastAddresses) {
                if (address.Address.ToString() != ip) continue;
                var physical = nic.GetPhysicalAddress().GetAddressBytes();
                if (physical.Length == 6) { mac = BitConverter.ToString(physical).Replace("-", ""); return; }
            }
        }
        throw new IOException("找不到连接校园网的网卡。");
    }
    internal static HttpRequestMessage Login(Settings s, string ip, string mac) {
        var fields = new Dictionary<string,string>();
        fields.Add("callback", "dr1003");
        if (s.Campus == "淮南") {
            fields.Add("DDDDD", Account(s)); fields.Add("upass", s.Password); fields.Add("0MKKey", "123456");
            const string endpoint = "http://10.255.0.19/drcom/login";
            if (s.Connection == "网线") return new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new FormUrlEncodedContent(fields) };
            return new HttpRequestMessage(HttpMethod.Get, endpoint + "?" + FormData(fields));
        }
        fields.Add("login_method", "1"); fields.Add("user_account", ",0," + Account(s)); fields.Add("user_password", s.Password);
        fields.Add("wlan_user_ip", ip); fields.Add("wlan_user_mac", mac); fields.Add("wlan_ac_ip", "172.24.255.254");
        fields.Add("wlan_ac_name", "BRAS"); fields.Add("wlan_user_ipv6", ""); fields.Add("wlan_vlan_id", "0");
        fields.Add("jsVersion", "4.2"); fields.Add("terminal_type", "1"); fields.Add("lang", "zh-cn");
        return new HttpRequestMessage(HttpMethod.Get, "http://172.24.34.2:801/eportal/portal/login?" + FormData(fields));
    }
    internal static int ParseStatus(string body) {
        string json = body.Trim().TrimEnd(';').Trim();
        if (json.StartsWith("dr1001(", StringComparison.Ordinal) && json.EndsWith(")", StringComparison.Ordinal))
            json = json.Substring(7, json.Length - 8);
        if (!json.StartsWith("{", StringComparison.Ordinal)) return -1;
        try {
            var obj = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
            object value;
            if (obj == null || !obj.TryGetValue("result", out value)) return -1;
            switch (Convert.ToString(value, CultureInfo.InvariantCulture)) { case "0": return 0; case "1": return 1; default: return -1; }
        } catch (ArgumentException) { return -1; } catch (InvalidOperationException) { return -1; }
    }
    async Task<int> Status(string host, CancellationToken token) {
        string url = "http://" + host + "/drcom/chkstatus?callback=dr1001&jsVersion=4.2&lang=zh&v=" +
            DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        using (var request = new HttpRequestMessage(HttpMethod.Get, url))
        using (var response = await http.SendAsync(request, token)) {
            if (!response.IsSuccessStatusCode) return -1;
            return ParseStatus(await response.Content.ReadAsStringAsync());
        }
    }
    internal async Task<string> Check(Settings settings, CancellationToken token) {
        settings.Validate();
        string host = settings.Campus == "合肥" ? "172.24.34.2" : "10.255.0.19";
        int state = await Status(host, token);
        if (state == 1) return "校园网已认证";
        if (state != 0) return "未识别认证状态，请检查校区或在浏览器登录";
        string ip = "", mac = "";
        if (settings.Campus == "合肥") LocalAdapter(host, out ip, out mac);
        token.ThrowIfCancellationRequested();
        using (var request = Login(settings, ip, mac))
        using (var response = await http.SendAsync(request, token)) {
            if ((int)response.StatusCode >= 400) return "认证请求失败，请检查账号、出口和网络";
        }
        await Task.Delay(1000, token);
        return await Status(host, token) == 1 ? "已自动登录并确认在线" : "尚未确认登录成功，请检查账号、密码和出口";
    }
}
