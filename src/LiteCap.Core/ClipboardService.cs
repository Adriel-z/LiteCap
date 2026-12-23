using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteCap.Core;

public sealed record ClipboardCopyResult(bool Success, string? Error);

public static class ClipboardService
{
    /// <summary>Places lossless PNG (with alpha and optional hidden watermark) plus a compatible bitmap on the clipboard.</summary>
    public static ClipboardCopyResult SetImage(Bitmap source, string? hiddenPayload, Color matteColor)
    {
        Exception? last = null;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                byte[] png = ImageExporter.EncodePngBytes(source, hiddenPayload);
                var flat = ImageExporter.CreateOpaqueCopy(source, matteColor);
                var data = new DataObject();
                data.SetData("PNG", false, new MemoryStream(png));
                data.SetData(DataFormats.Bitmap, true, flat);
                Clipboard.SetDataObject(data, true);
                return new ClipboardCopyResult(true, null);
            }
            catch (ExternalException ex)
            {
                last = ex;
                Thread.Sleep(70 + attempt * 30);
            }
            catch (Exception ex)
            {
                last = ex;
                break;
            }
        }
        return new ClipboardCopyResult(false, last?.Message ?? "剪贴板正被其他程序占用");
    }
}
