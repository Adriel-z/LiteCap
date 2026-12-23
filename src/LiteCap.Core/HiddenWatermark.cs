using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace LiteCap.Core;

/// <summary>
/// Invisible watermark for lossless screenshots. Data is stored in the least-significant
/// bits of RGB channels, using a small header ("LCW1"), UTF-8 payload and CRC32.
/// Any pixel modification, lossy re-encode or resampling destroys the watermark by design.
/// </summary>
public static class HiddenWatermark
{
    public const string MetadataPrefix = "LiteCapHW1:";
    private static readonly byte[] Magic = { (byte)'L', (byte)'C', (byte)'W', (byte)'1' };
    private const int HeaderBytes = 8; // magic + int32 length
    private const int TrailerBytes = 4; // crc32
    private const int BitsPerPixel = 3;

    public static string EncodeMetadata(string payload) =>
        MetadataPrefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(payload));

    public static bool TryDecodeMetadata(string? comment, out string payload)
    {
        payload = "";
        if (string.IsNullOrWhiteSpace(comment)) return false;
        var idx = comment.IndexOf(MetadataPrefix, StringComparison.Ordinal);
        if (idx < 0) return false;
        var b64 = comment[(idx + MetadataPrefix.Length)..].Trim();
        // Stop at whitespace so adjoining container metadata does not break decoding.
        var ws = b64.IndexOfAny(new[] { ' ', '\t', '\r', '\n' });
        if (ws >= 0) b64 = b64[..ws];
        try
        {
            payload = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
            return payload.Length > 0;
        }
        catch { payload = ""; return false; }
    }

    public static int CapacityBytes(Bitmap bitmap)
    {
        if (bitmap.Width <= 0 || bitmap.Height <= 0) return 0;
        long bits = (long)bitmap.Width * bitmap.Height * BitsPerPixel;
        return (int)Math.Max(0, bits / 8 - HeaderBytes - TrailerBytes);
    }

    public static void Embed(Bitmap bitmap, string payload)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        ArgumentNullException.ThrowIfNull(payload);
        if (bitmap.PixelFormat != PixelFormat.Format32bppArgb)
            throw new LiteCapException("watermark_format", "隐匿水印仅支持 32 位 ARGB 位图。");

        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        int capacity = CapacityBytes(bitmap);
        if (payloadBytes.Length > capacity)
            throw new LiteCapException("watermark_too_long",
                $"隐匿水印内容过长：当前画面最多容纳 {capacity} 字节（UTF-8），实际为 {payloadBytes.Length} 字节。可缩短内容或扩大区域。");

        var data = new byte[HeaderBytes + payloadBytes.Length + TrailerBytes];
        Buffer.BlockCopy(Magic, 0, data, 0, Magic.Length);
        WriteInt32(data, 4, payloadBytes.Length);
        Buffer.BlockCopy(payloadBytes, 0, data, HeaderBytes, payloadBytes.Length);
        WriteUInt32(data, HeaderBytes + payloadBytes.Length, Crc32(data.AsSpan(0, HeaderBytes + payloadBytes.Length)));
        WriteBits(bitmap, data);
    }

    public static bool TryExtract(Bitmap bitmap, out string payload)
    {
        payload = "";
        try
        {
            using var argb = ToArgb(bitmap);
            var headerBits = (HeaderBytes + TrailerBytes) * 8;
            if ((long)argb.Width * argb.Height * BitsPerPixel < headerBits) return false;
            var headerData = new byte[HeaderBytes];
            ReadBits(argb, 0, HeaderBytes * 8, headerData);
            if (!headerData.AsSpan(0, 4).SequenceEqual(Magic)) return false;
            int length = ReadInt32(headerData, 4);
            int capacity = CapacityBytes(argb);
            if (length < 0 || length > capacity) return false;

            var data = new byte[HeaderBytes + length + TrailerBytes];
            ReadBits(argb, 0, data.Length * 8, data);
            uint expected = Crc32(data.AsSpan(0, HeaderBytes + length));
            uint actual = ReadUInt32(data, HeaderBytes + length);
            if (expected != actual) return false;
            payload = Encoding.UTF8.GetString(data, HeaderBytes, length);
            return true;
        }
        catch
        {
            payload = "";
            return false;
        }
    }

    private static Bitmap ToArgb(Bitmap source)
    {
        if (source.PixelFormat == PixelFormat.Format32bppArgb)
            return source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format32bppArgb);
        return source.Clone(new Rectangle(0, 0, source.Width, source.Height), PixelFormat.Format32bppArgb);
    }

    private static void WriteBits(Bitmap bitmap, byte[] data)
    {
        var bd = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride;
            var buffer = new byte[stride * bitmap.Height];
            Marshal.Copy(bd.Scan0, buffer, 0, buffer.Length);
            int totalBits = data.Length * 8;
            for (int bit = 0; bit < totalBits; bit++)
            {
                int value = (data[bit >> 3] >> (bit & 7)) & 1;
                int pixel = bit / BitsPerPixel;
                int channel = bit % BitsPerPixel;
                int x = pixel % bitmap.Width;
                int y = pixel / bitmap.Width;
                int offset = y * stride + x * 4 + channel;
                buffer[offset] = (byte)((buffer[offset] & 0xFE) | value);
            }
            Marshal.Copy(buffer, 0, bd.Scan0, buffer.Length);
        }
        finally { bitmap.UnlockBits(bd); }
    }

    private static void ReadBits(Bitmap bitmap, long startBit, int bitCount, byte[] output)
    {
        var bd = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride;
            var buffer = new byte[stride * bitmap.Height];
            Marshal.Copy(bd.Scan0, buffer, 0, buffer.Length);
            for (int i = 0; i < bitCount; i++)
            {
                long bit = startBit + i;
                long pixel = bit / BitsPerPixel;
                int channel = (int)(bit % BitsPerPixel);
                int x = (int)(pixel % bitmap.Width);
                int y = (int)(pixel / bitmap.Width);
                int offset = y * stride + x * 4 + channel;
                if ((buffer[offset] & 1) != 0) output[i >> 3] |= (byte)(1 << (i & 7));
            }
        }
        finally { bitmap.UnlockBits(bd); }
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in data)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
        }
        return ~crc;
    }

    private static void WriteInt32(byte[] buffer, int offset, int value) =>
        BitConverter.TryWriteBytes(buffer.AsSpan(offset, 4), value);

    private static void WriteUInt32(byte[] buffer, int offset, uint value) =>
        BitConverter.TryWriteBytes(buffer.AsSpan(offset, 4), value);

    private static int ReadInt32(byte[] buffer, int offset) => BitConverter.ToInt32(buffer, offset);
    private static uint ReadUInt32(byte[] buffer, int offset) => BitConverter.ToUInt32(buffer, offset);
}
