namespace LiteCap.Core;

public static class FileNaming
{
    public static string BuildBaseName(DateTime now, string timestampFormat, string prefix)
    {
        var cleanPrefix = SettingsStore.SanitizePrefix(prefix, "shot");
        string timestamp;
        try { timestamp = now.ToString(string.IsNullOrWhiteSpace(timestampFormat) ? "yyyyMMdd_HHmmss" : timestampFormat); }
        catch { timestamp = now.ToString("yyyyMMdd_HHmmss"); }
        timestamp = SettingsStore.SanitizeFileComponent(timestamp, 48);
        if (timestamp.Length == 0) timestamp = now.ToString("yyyyMMdd_HHmmss");
        return $"{cleanPrefix}_{timestamp}";
    }

    /// <summary>Returns a non-existing path; repeated captures in one second get _2, _3, ...</summary>
    public static string UniquePath(string directory, string baseName, string extension)
    {
        if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("输出目录不能为空。", nameof(directory));
        extension = extension.TrimStart('.');
        directory = Path.GetFullPath(directory);
        for (int i = 1; i < 10000; i++)
        {
            var candidate = Path.Combine(directory, baseName + (i == 1 ? "" : "_" + i) + "." + extension);
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
        return Path.Combine(directory, baseName + "_" + Guid.NewGuid().ToString("N")[..6] + "." + extension);
    }

    /// <summary>Builds the next collision candidate: shot_..._2.png, shot_..._3.png, ...</summary>
    public static string SiblingCandidate(string path, int number)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        return Path.Combine(dir, stem + "_" + Math.Max(2, number) + ext);
    }

    public static (string Path, string Format) PlanImage(string? outputPath, string? requestedFormat,
        string? defaultFormat, string outputDirectory, string prefix, string timestampFormat, DateTime now)
    {
        ImageFormatInfo? requested = null;
        if (!string.IsNullOrWhiteSpace(requestedFormat))
            requested = ImageFormats.Find(requestedFormat)
                        ?? throw new LiteCapException("format_invalid",
                            $"不支持的图片格式「{requestedFormat}」。支持：{string.Join(", ", ImageFormats.All.Select(x => x.Key))}。");

        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            var path = Path.GetFullPath(outputPath.Trim());
            if (Directory.Exists(path))
            {
                var fmt = requested ?? ImageFormats.Find(defaultFormat) ?? ImageFormats.All[0];
                var baseName = BuildBaseName(now, timestampFormat, prefix);
                return (UniquePath(path, baseName, fmt.Extension), fmt.Key);
            }
            var ext = ImageFormats.Find(Path.GetExtension(path));
            ImageFormatInfo chosen;
            if (requested != null) chosen = requested;
            else if (ext != null) chosen = ext;
            else chosen = ImageFormats.Find(defaultFormat) ?? ImageFormats.All[0];

            if (ext == null)
                path += "." + chosen.Extension;
            else if (!string.Equals(ext.Key, chosen.Key, StringComparison.OrdinalIgnoreCase))
                path = Path.ChangeExtension(path, chosen.Extension);
            return (path, chosen.Key);
        }

        var chosenDefault = requested ?? ImageFormats.Find(defaultFormat) ?? ImageFormats.All[0];
        var name = BuildBaseName(now, timestampFormat, prefix);
        return (UniquePath(outputDirectory, name, chosenDefault.Extension), chosenDefault.Key);
    }

    public static (string Path, string Format) PlanRecording(string? outputPath, string? requestedFormat,
        string? defaultFormat, string outputDirectory, string prefix, string timestampFormat, DateTime now)
    {
        RecordingFormatInfo? requested = null;
        if (!string.IsNullOrWhiteSpace(requestedFormat))
            requested = RecordingFormats.Find(requestedFormat)
                        ?? throw new LiteCapException("format_invalid",
                            $"不支持的录屏格式「{requestedFormat}」。支持：{string.Join(", ", RecordingFormats.All.Select(x => x.Key))}。");

        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            var path = Path.GetFullPath(outputPath.Trim());
            if (Directory.Exists(path))
            {
                var fmt = requested ?? RecordingFormats.Find(defaultFormat) ?? RecordingFormats.All[0];
                var baseName = BuildBaseName(now, timestampFormat, prefix);
                return (UniquePath(path, baseName, fmt.Extension), fmt.Key);
            }
            var ext = RecordingFormats.Find(Path.GetExtension(path));
            RecordingFormatInfo chosen;
            if (requested != null) chosen = requested;
            else if (ext != null) chosen = ext;
            else chosen = RecordingFormats.Find(defaultFormat) ?? RecordingFormats.All[0];

            if (ext == null)
                path += "." + chosen.Extension;
            else if (!string.Equals(ext.Key, chosen.Key, StringComparison.OrdinalIgnoreCase))
                path = Path.ChangeExtension(path, chosen.Extension);
            return (path, chosen.Key);
        }

        var chosenDefault = requested ?? RecordingFormats.Find(defaultFormat) ?? RecordingFormats.All[0];
        var name = BuildBaseName(now, timestampFormat, prefix);
        return (UniquePath(outputDirectory, name, chosenDefault.Extension), chosenDefault.Key);
    }
}
