using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("ONI 修改器")]
[assembly: AssemblyDescription("Oxygen Not Included 外部修改器（独立单文件版）")]
[assembly: AssemblyProduct("ONI-Trainer")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace ONITrainer
{
    internal static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        static void EnableDpiAwareness()
        {
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } // PER_MONITOR_AWARE_V2
            catch { try { SetProcessDPIAware(); } catch { } }
        }

        // 统一 UI 线程异常兜底：界面上偶发异常（含可访问性/UIA 在列表刷新瞬间的越界查询）
        // 不再弹出 .NET 崩溃对话框或直接退出，而是记录到 %APPDATA%\ONITrainer\ui-exception.log 并给出人话提示。
        static void InstallUiExceptionGuard()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                string detail;
                try
                {
                    detail = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + e.Exception;
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ONITrainer");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "ui-exception.log"), detail + "\r\n\r\n");
                }
                catch { }
                try
                {
                    MessageBox.Show("界面出现了一次异常，已记录日志，修改器会继续运行。\r\n\r\n如果反复出现，请把 「设置 → 打开日志目录」里的 ui-exception.log 发给作者。",
                        "ONI 修改器", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            };
        }

        [STAThread]
        static void Main(string[] args)
        {
            EnableDpiAwareness();
            TrainerSettings.Load();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            InstallUiExceptionGuard();
            MainForm f = new MainForm();
            Application.Run(f);
        }
    }
}