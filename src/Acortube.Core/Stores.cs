using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Acortube.Core;

/// <summary>다운로드 목록 저장/복원 (프로그램을 껐다 켜도 이어서 받기).</summary>
public static class QueueStore
{
    private static string FilePath() => Path.Combine(Paths.DataDir(), "queue.json");

    public static void Save(IEnumerable<DownloadJob> jobs)
    {
        var arr = new JsonArray();
        foreach (var j in jobs.Where(j => j.State != JobState.Done)) arr.Add(j.ToJson());
        try
        {
            Paths.WriteAtomic(FilePath(), arr.ToJsonString(Settings.WriteOptions));
        }
        catch (Exception) { }
    }

    public static List<DownloadJob> Load()
    {
        JsonNode? raw;
        try { raw = JsonNode.Parse(File.ReadAllText(FilePath())); }
        catch (Exception) { return new(); }
        var jobs = new List<DownloadJob>();
        if (raw is not JsonArray arr) return jobs;
        foreach (var item in arr.OfType<JsonObject>())
        {
            if (J.Str(item, "url").Length == 0) continue;
            try { jobs.Add(DownloadJob.FromJson(item)); }
            catch (Exception) { }
        }
        return jobs;
    }
}

/// <summary>다운로드 기록 한 줄.</summary>
public sealed class HistoryItem
{
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("filepath")] public string FilePath { get; set; } = "";
    [JsonPropertyName("summary")] public string Summary { get; set; } = "";
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("error")] public string Error { get; set; } = "";
    [JsonPropertyName("thumbnail")] public string Thumbnail { get; set; } = "";
    [JsonPropertyName("time")] public string Time { get; set; } = "";
}

/// <summary>다운로드 기록 (history.json).</summary>
public sealed class History
{
    public const int MaxItems = 500;
    public List<HistoryItem> Items { get; private set; } = new();
    private readonly string _path = Path.Combine(Paths.DataDir(), "history.json");

    public History() => Load();

    public void Load()
    {
        Items = new();
        try
        {
            if (JsonNode.Parse(File.ReadAllText(_path)) is not JsonArray arr) return;
            foreach (var o in arr.OfType<JsonObject>())
            {
                Items.Add(new HistoryItem
                {
                    Title = J.Str(o, "title"), Url = J.Str(o, "url"), FilePath = J.Str(o, "filepath"),
                    Summary = J.Str(o, "summary"), Ok = J.Truthy(o, "ok"), Error = J.Str(o, "error"),
                    Thumbnail = J.Str(o, "thumbnail"), Time = J.Str(o, "time"),
                });
            }
        }
        catch (Exception) { Items = new(); }
    }

    public void Save()
    {
        try
        {
            Paths.WriteAtomic(_path, JsonSerializer.Serialize(Items.Take(MaxItems).ToList(), Settings.WriteOptions));
        }
        catch (Exception) { }
    }

    public HistoryItem Add(string title, string url, string? filepath, string summary, bool ok,
        string? error = null, string? thumbnail = null)
    {
        var item = new HistoryItem
        {
            Title = title, Url = url, FilePath = filepath ?? "", Summary = summary, Ok = ok,
            Error = error ?? "", Thumbnail = thumbnail ?? "", Time = Utils.NowIso(),
        };
        Items.Insert(0, item);
        if (Items.Count > MaxItems) Items.RemoveRange(MaxItems, Items.Count - MaxItems);
        Save();
        return item;
    }

    public void Remove(HistoryItem item)
    {
        if (Items.Remove(item)) Save();
    }

    public void Clear()
    {
        Items = new();
        Save();
    }
}
