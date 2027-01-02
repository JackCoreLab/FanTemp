using System;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using FanTemp.src.SystemServices;

namespace FanTemp
{
    internal static class Program
    {
        // All copies run by this account write to the same profile, even across sessions.
        internal static Mutex OpenInstance(string accountSid, out bool first) =>
            new(false, @"Global\FanTemp_Instance_" + accountSid, out first);

        internal static void ConfigureApplication()
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            // Use the same locale-dependent default font as .NET Framework WinForms.
            Application.SetDefaultFont(SystemFonts.DefaultFont);
            ToolStripManager.Renderer = new ClassicMenuRenderer();
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        }

        [STAThread]
        static void Main()
        {
            using var account = WindowsIdentity.GetCurrent();
            using var instance = OpenInstance(account.User!.Value, out bool first);
            if (!first) return;

            PortablePaths.Initialize(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            ConfigureApplication();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += Application_ThreadException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            finally
            {
                StopFanControl();
            }
        }

        // 先交还硬件控制，再记录异常或等待用户关闭错误提示。
        static void StopFanControl()
        {
            try { HardwareMonitor.Instance?.Fans.Stop(); }
            catch (Exception ex) { LogCrash(ex, "FanControl_Stop"); }
        }

        // --- 异常处理委托 ---
        static void Application_ThreadException(object sender, ThreadExceptionEventArgs e)
        {
            StopFanControl();
            LogCrash(e.Exception, "UI_Thread");
        }

        static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            StopFanControl();
            LogCrash(e.ExceptionObject as Exception, "Background_Thread");
        }

        // --- 写入 crash.log 的核心方法 ---
        static void LogCrash(Exception? ex, string source)
        {
            if (ex == null) return;

            try
            {
                Directory.CreateDirectory(PortablePaths.DataDirectory);
                string logPath = PortablePaths.ErrorLog;
                
                string errorMsg = "==================================================\n" +
                                  $"[Time]: {DateTime.Now}\n" +
                                  $"[Source]: {source}\n" +
                                  $"[Message]: {ex.Message}\n" +
                                  $"[Stack]:\n{ex.StackTrace}\n" +
                                  "==================================================\n\n";

                File.AppendAllText(logPath, errorMsg);

                // 只有真的崩了才弹窗提示用户
                MessageBox.Show($"程序遇到致命错误！\n错误日志已保存至：{logPath}\n\n原因：{ex.Message}", 
                                "FanTemp Crash", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch 
            {
                // 如果日志都写不进去，通常是磁盘满了或权限极度受限，只能忽略
            }
        }
    }
}
