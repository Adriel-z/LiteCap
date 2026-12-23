using System.Threading;
using System.Windows.Forms;

namespace LiteCap.App;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            AppLog.Error("界面线程未处理异常", e.Exception);
            try { MessageBox.Show("LiteCap 遇到意外错误：\n" + e.Exception.Message + "\n\n详细信息已写入日志。", "LiteCap", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            AppLog.Error("后台未处理异常", e.ExceptionObject as Exception);

        using var mutex = new Mutex(true, @"Local\LiteCap.Instance.v1", out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show("LiteCap 已经在运行。\n请查看任务栏右下角系统托盘中的 LiteCap 图标。", "LiteCap",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Application.Run(new MainForm(args));
        }
        catch (Exception ex)
        {
            AppLog.Error("启动失败", ex);
            try { MessageBox.Show("LiteCap 启动失败：\n" + ex.Message + "\n\n详细信息已写入日志。", "LiteCap", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
        }
    }
}
