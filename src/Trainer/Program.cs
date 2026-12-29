using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: AssemblyTitle("ONI-Trainer")]
[assembly: AssemblyDescription("Oxygen Not Included External Trainer (Standalone Portable)")]
[assembly: AssemblyProduct("ONI-Trainer")]
[assembly: AssemblyVersion("2.10.0.0")]
[assembly: AssemblyFileVersion("2.10.0.0")]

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

        // 统一 UI 线程异常兜底：记录到 %APPDATA%\ONITrainer\ui-exception.log 并给出清晰提示，不崩溃退出。
        static void InstallUiExceptionGuard()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                string detail;
                try
                {
                    detail = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + e.Exception;
                    string dir = TrainerSettings.AppDataDir;
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "ui-exception.log"), detail + "\r\n\r\n");
                }
                catch { }
                try
                {
                    MessageBox.Show(
                        ONITrainer.Ui.TrainerL10n.T(
                            "界面出现了一次异常，已记录日志，修改器会继续运行。\r\n\r\n如果反复出现，请在「设置 → 打开日志目录」查看 ui-exception.log。",
                            "A minor UI error occurred and was logged. The trainer will continue running.\r\n\r\nIf this keeps happening, check ui-exception.log via Settings -> Open Logs."),
                        ONITrainer.Ui.TrainerL10n.T("ONI 修改器", "ONI-Trainer"),
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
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