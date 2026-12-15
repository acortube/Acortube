using System.Globalization;

namespace Acortube.Core;

/// <summary>
/// yt-dlp 출력 줄 파싱. yt-dlp 에 직접 정의한 출력 형식을 넘겨서 기계가 읽기 쉬운 줄을 받는다.
///   TGP|status|downloaded|total|estimate|speed|eta|frag_i|frag_n|vcodec|acodec|tmpfilename  (진행률)
///   TGR|stream0_size|stream1_size|single_size   (다운로드 직전: 받을 스트림 크기)
///   TGS|stage                                   (단계)
///   TGF|/final/path.mp4                         (최종 파일)
/// </summary>
public static class ProgressParser
{
    public const string PProgress = "TGP|";
    public const string PStreams = "TGR|";
    public const string PStage = "TGS|";
    public const string PFile = "TGF|";

    public const string ProgressTemplate =
        "download:" + PProgress
        + "%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s"
        + "|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s"
        + "|%(progress.fragment_index)s|%(progress.fragment_count)s"
        + "|%(info.vcodec)s|%(info.acodec)s|%(progress.tmpfilename)s";

    public static readonly string[] PrintArgs =
    {
        "-O", "before_dl:" + PStreams
            + "%(requested_formats.0.filesize,requested_formats.0.filesize_approx)s"
            + "|%(requested_formats.1.filesize,requested_formats.1.filesize_approx)s"
            + "|%(filesize,filesize_approx)s",
        "-O", "post_process:" + PStage + "postprocess",
        "-O", "after_move:" + PFile + "%(filepath)s",
    };

    private const int NFields = 11;

    internal static double? Num(string? s)
    {
        s = (s ?? "").Trim();
        if (s.Length == 0 || s is "NA" or "None" or "null") return null;
        return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    private static string? Text(string? s)
    {
        s = (s ?? "").Trim();
        return s is "" or "NA" or "None" ? null : s;
    }

    public static ParsedLine? Parse(string line)
    {
        line = line.TrimEnd('\r', '\n');
        if (line.StartsWith(PProgress, StringComparison.Ordinal))
        {
            // 파일 경로는 마지막 칸이라 '|' 가 들어 있어도 안전
            var parts = line[PProgress.Length..].Split('|', NFields).ToList();
            while (parts.Count < NFields) parts.Add("");
            var total = Num(parts[2]) ?? Num(parts[3]);
            var status = parts[0].Trim();
            return new ParsedLine("progress", Progress: new Progress
            {
                Status = status.Length > 0 ? status : "downloading",
                Downloaded = Num(parts[1]),
                Total = total,
                Speed = Num(parts[4]),
                Eta = Num(parts[5]),
                FragIndex = Num(parts[6]),
                FragCount = Num(parts[7]),
                VCodec = Text(parts[8]),
                ACodec = Text(parts[9]),
                TmpFilename = Text(parts[10]),
            });
        }
        if (line.StartsWith(PStreams, StringComparison.Ordinal))
        {
            var parts = line[PStreams.Length..].Split('|').Concat(new[] { "", "", "" }).Take(3).ToArray();
            List<double?> sizes;
            if (parts[0].Trim() is "NA" or "" && parts[1].Trim() is "NA" or "")
                sizes = new() { Num(parts[2]) };          // 영상+음성이 합쳐진 하나짜리
            else
                sizes = new() { Num(parts[0]), Num(parts[1]) };
            return new ParsedLine("streams", Streams: sizes);
        }
        if (line.StartsWith(PStage, StringComparison.Ordinal))
            return new ParsedLine("stage", Text: line[PStage.Length..].Trim());
        if (line.StartsWith(PFile, StringComparison.Ordinal))
            return new ParsedLine("file", Text: line[PFile.Length..].Trim());
        return null;
    }

    /// <summary>여러 스트림(영상→음성)을 하나의 진행률로 합친다 (0~1).</summary>
    public static double? OverallFraction(IReadOnlyList<double?> sizes, int index, double? current)
    {
        int n = sizes.Count;
        if (n == 0) return current;
        index = Math.Min(index, n - 1);
        double cur = current ?? 0.0;
        if (sizes.All(s => s is > 0 or < 0))
        {
            double total = sizes.Sum(s => s!.Value);
            double done = sizes.Take(index).Sum(s => s!.Value);
            return Math.Clamp((done + sizes[index]!.Value * cur) / total, 0.0, 1.0);
        }
        // 크기를 모르면 영상이 대부분을 차지한다고 가정
        double[] weights = n == 2 ? new[] { 0.85, 0.15 } : Enumerable.Repeat(1.0 / n, n).ToArray();
        return Math.Clamp(weights.Take(index).Sum() + weights[index] * cur, 0.0, 1.0);
    }
}

public sealed record ParsedLine(string Kind, Progress? Progress = null, List<double?>? Streams = null, string? Text = null);

public sealed class Progress
{
    public string Status { get; init; } = "downloading";
    public double? Downloaded { get; init; }
    public double? Total { get; init; }
    public double? Speed { get; init; }
    public double? Eta { get; init; }
    public double? FragIndex { get; init; }
    public double? FragCount { get; init; }
    public string? VCodec { get; init; }
    public string? ACodec { get; init; }
    public string? TmpFilename { get; init; }

    public double? Fraction
    {
        get
        {
            if (Status == "finished") return 1.0;
            if (Total is > 0 && Downloaded != null) return Math.Clamp(Downloaded.Value / Total.Value, 0.0, 1.0);
            if (FragCount is > 0 && FragIndex != null) return Math.Clamp(FragIndex.Value / FragCount.Value, 0.0, 1.0);
            return null;
        }
    }

    /// <summary>'audio' / 'video' / 'both' / 'unknown'</summary>
    public string StreamKind
    {
        get
        {
            var v = VCodec; var a = ACodec;
            if (v == "none" && !string.IsNullOrEmpty(a) && a != "none") return "audio";
            if (a == "none" && !string.IsNullOrEmpty(v) && v != "none") return "video";
            if (!string.IsNullOrEmpty(v) && !string.IsNullOrEmpty(a) && v != "none" && a != "none") return "both";
            return "unknown";
        }
    }
}
