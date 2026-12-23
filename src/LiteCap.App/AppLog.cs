using System.Text;
using LiteCap.Core;

namespace LiteCap.App;

internal static class AppLog
{
    public static void Error(string context, Exception? ex)
    {
        try
        {
            var dir = Path.Combine(SettingsStore.ResolveDataDirectory(), "logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "litecap.log");
            var sb = new StringBuilder();
            sb.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] ").Append(context).Append(": ");
            sb.AppendLine(ex?.ToString() ?? "(no exception)");
            File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
        }
        catch { }
    }
}
