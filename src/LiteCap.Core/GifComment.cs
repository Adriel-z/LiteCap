using System.Text;

namespace LiteCap.Core;

/// <summary>Minimal GIF comment-extension reader/writer for LiteCap hidden metadata.</summary>
public static class GifComment
{
    public static bool AppendComment(string path, string comment)
    {
        try
        {
            var data = File.ReadAllBytes(path);
            if (data.Length < 14 || data[^1] != 0x3B) return false;
            var header = Encoding.ASCII.GetString(data, 0, 6);
            if (header is not ("GIF87a" or "GIF89a")) return false;

            var text = Encoding.UTF8.GetBytes(comment);
            using var ext = new MemoryStream();
            ext.WriteByte(0x21); ext.WriteByte(0xFE);
            int offset = 0;
            while (offset < text.Length)
            {
                int chunk = Math.Min(255, text.Length - offset);
                ext.WriteByte((byte)chunk);
                ext.Write(text, offset, chunk);
                offset += chunk;
            }
            ext.WriteByte(0x00);
            var extension = ext.ToArray();

            var tmp = path + ".gifcomment-" + Guid.NewGuid().ToString("N")[..6];
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(data, 0, data.Length - 1);
                fs.Write(extension, 0, extension.Length);
                fs.WriteByte(0x3B);
            }
            File.Move(tmp, path, true);
            return true;
        }
        catch { return false; }
    }

    public static bool TryExtractComment(string path, out string comment)
    {
        comment = "";
        try
        {
            var data = File.ReadAllBytes(path);
            if (data.Length < 14) return false;
            var header = Encoding.ASCII.GetString(data, 0, 6);
            if (header is not ("GIF87a" or "GIF89a")) return false;
            int pos = 13;
            int packed = data[10];
            if ((packed & 0x80) != 0) pos += 3 * (1 << ((packed & 0x07) + 1));
            if (pos >= data.Length) return false;

            while (pos < data.Length)
            {
                byte block = data[pos++];
                if (block == 0x3B) break;
                if (block == 0x21)
                {
                    if (pos >= data.Length) break;
                    byte label = data[pos++];
                    if (label == 0xFE)
                    {
                        using var ms = new MemoryStream();
                        while (pos < data.Length)
                        {
                            int len = data[pos++];
                            if (len == 0) break;
                            if (pos + len > data.Length) return false;
                            ms.Write(data, pos, len);
                            pos += len;
                        }
                        var text = Encoding.UTF8.GetString(ms.ToArray());
                        if (HiddenWatermark.TryDecodeMetadata(text, out var payload)) { comment = payload; return true; }
                    }
                    else if (label == 0x01)
                    {
                        // Plain text extension starts with a fixed 13-byte header block.
                        if (pos >= data.Length) break;
                        int first = data[pos++];
                        pos += first;
                        pos = SkipSubBlocks(data, pos);
                    }
                    else
                    {
                        pos = SkipSubBlocks(data, pos);
                    }
                }
                else if (block == 0x2C)
                {
                    if (pos + 9 > data.Length) break;
                    int imagePacked = data[pos + 8];
                    pos += 9;
                    if ((imagePacked & 0x80) != 0) pos += 3 * (1 << ((imagePacked & 0x07) + 1));
                    if (pos >= data.Length) break;
                    pos++; // LZW minimum code size
                    pos = SkipSubBlocks(data, pos);
                }
                else
                {
                    break;
                }
            }
            return false;
        }
        catch { comment = ""; return false; }
    }

    private static int SkipSubBlocks(byte[] data, int pos)
    {
        while (pos < data.Length)
        {
            int len = data[pos++];
            if (len == 0) return pos;
            pos += len;
        }
        return pos;
    }
}
