using System;
using System.IO;
using System.Security.Cryptography;
using System.Xml.Serialization;

public sealed class Settings
{
    public string Campus = "合肥", Network = "校内", Connection = "Wi-Fi", Account = "", Password = "";
    public int Seconds = 600;
    internal static string[] Networks(string campus) {
        return campus == "淮南" ? new[] { "校内", "移动", "电信", "联通", "教职工" } : new[] { "校内", "移动", "电信" };
    }
    internal void Validate() {
        if ((Campus != "合肥" && Campus != "淮南") || Array.IndexOf(Networks(Campus), Network) < 0 ||
            (Connection != "Wi-Fi" && Connection != "网线") || String.IsNullOrWhiteSpace(Account) ||
            String.IsNullOrEmpty(Password) || Seconds < 5 || Seconds > 86400)
            throw new InvalidDataException("请检查校区、账号、密码和检查间隔。");
        if (Account.Contains("@")) throw new InvalidDataException("请填写不含运营商后缀的账号，在“登录出口”选择运营商。");
    }
    internal static Settings Load(string folder) {
        string path = Path.Combine(folder, "settings.dat");
        if (!File.Exists(path)) return null;
        byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
        try {
            using (var stream = new MemoryStream(plain)) {
                var saved = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(stream);
                saved.Validate();
                return saved;
            }
        } finally { Array.Clear(plain, 0, plain.Length); }
    }
    internal void Save(string folder) {
        Validate();
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "settings.dat");
        string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        try {
            using (var stream = new MemoryStream()) {
                new XmlSerializer(typeof(Settings)).Serialize(stream, this);
                byte[] plain = stream.ToArray();
                try { File.WriteAllBytes(temp, ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser)); }
                finally { Array.Clear(plain, 0, plain.Length); }
            }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
