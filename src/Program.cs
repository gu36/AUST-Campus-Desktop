using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("安理校园网助手")]
[assembly: AssemblyProduct("AUST Campus Desktop Community")]
[assembly: AssemblyVersion("1.0.0.0")]

internal static class Program
{
    internal const string FileName = "AUST-Campus-Desktop.exe";
    internal static string DataFolder {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AUST-Campus-Community"); }
    }

    // Installation is per user. Protect existing unrelated files and replace complete files atomically.
    internal static void Install(string source, string desktop)
    {
        string target = Path.Combine(desktop, FileName);
        if (String.Equals(target, source, StringComparison.OrdinalIgnoreCase)) return;
        if (File.Exists(target)) {
            if (FileVersionInfo.GetVersionInfo(target).ProductName != "AUST Campus Desktop Community")
                throw new IOException("桌面已有同名文件。请先为它改名。");
            using (var sha = SHA256.Create())
            using (var a = File.OpenRead(source))
            using (var b = File.OpenRead(target))
                if (Convert.ToBase64String(sha.ComputeHash(a)) == Convert.ToBase64String(sha.ComputeHash(b))) return;
        }
        string temp = Path.Combine(desktop, Guid.NewGuid().ToString("N") + ".tmp");
        try {
            File.Copy(source, temp);
            if (File.Exists(target)) File.Replace(temp, target, null);
            else File.Move(temp, target);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var mutex = new Mutex(false, @"Local\AUSTCampusCommunity1")) {
            bool acquired;
            try { acquired = mutex.WaitOne(0); } catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) { MessageBox.Show("助手已经打开。如需更新，请先关闭原窗口。", "安理校园网助手"); return; }
            try {
                Install(Application.ExecutablePath, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                using (var form = new CampusForm(DataFolder, new Portal())) Application.Run(form);
            } catch (Exception) {
                MessageBox.Show("启动失败。请确认桌面可写、同名文件属于本程序，且旧版窗口已关闭。", "安理校园网助手");
            } finally { mutex.ReleaseMutex(); }
        }
    }
}
