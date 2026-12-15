using Acortube.Core;
using Avalonia.Media.Imaging;

namespace Acortube.UI;

/// <summary>썸네일 이미지를 내려받아 기억해 둔다 (같은 주소는 한 번만).</summary>
public static class ThumbLoader
{
    private static readonly HttpClient Http = CreateHttp();
    private static readonly Dictionary<string, Task<Bitmap?>> Cache = new();
    private static readonly Queue<string> Order = new();
    private const int MaxCache = 300;

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppInfo.Name}/{AppInfo.Version}");
        return c;
    }

    public static Task<Bitmap?> Load(string? url)
    {
        if (string.IsNullOrEmpty(url)) return Task.FromResult<Bitmap?>(null);
        if (Cache.TryGetValue(url, out var t)) return t;
        t = Fetch(url);
        Cache[url] = t;
        Order.Enqueue(url);
        while (Order.Count > MaxCache) Cache.Remove(Order.Dequeue());
        return t;
    }

    private static async Task<Bitmap?> Fetch(string url)
    {
        try
        {
            var bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
            return await Task.Run(() =>
            {
                using var ms = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(ms, 480);
            }).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
