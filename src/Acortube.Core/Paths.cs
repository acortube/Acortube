using System.Text.Json;

namespace Acortube.Core;

/// <summary>앱 데이터/바이너리/리소스 경로.</summary>
public static class Paths
{
    public static bool IsWindows => OperatingSystem.IsWindows();
    public static bool IsMac => OperatingSystem.IsMacOS();

    private static bool _moveFailed;

    /// <summary>설정, 기록, 내려받은 도구(bin)를 두는 사용자별 폴더.</summary>
    public static string DataDir()
    {
        string p;
        var overrideDir = Environment.GetEnvironmentVariable("TUBEGET_HOME");
        if (!string.IsNullOrEmpty(overrideDir))
        {
            p = overrideDir;
        }
        else if (IsWindows)
        {
            var appdata = Environment.GetEnvironmentVariable("APPDATA");
            if (string.IsNullOrEmpty(appdata))
                appdata = Path.Combine(Home(), "AppData", "Roaming");
            p = Migrate(Path.Combine(appdata, "TubeGet"), Path.Combine(appdata, "Acortube"));
        }
        else if (IsMac)
        {
            var b = Path.Combine(Home(), "Library", "Application Support");
            p = Migrate(Path.Combine(b, "TubeGet"), Path.Combine(b, "Acortube"));
        }
        else
        {
            var b = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(b)) b = Path.Combine(Home(), ".config");
            p = Migrate(Path.Combine(b, "tubeget"), Path.Combine(b, "acortube"));
        }
        Directory.CreateDirectory(p);
        return p;
    }

    public static string Home() => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>
    /// 예전 이름(TubeGet)의 폴더가 있으면 새 이름(Acortube)으로 한 번 옮긴다.
    /// 옮기지 못하면(다른 프로그램이 쓰는 중 등) 예전 폴더를 그대로 쓴다.
    /// </summary>
    internal static string Migrate(string old, string @new)
    {
        if (Directory.Exists(@new) || !Directory.Exists(old))
            return @new;
        if (!LooksLikeOurs(old))
            return @new;   // 같은 이름의 다른 프로그램('TubeGet')이 쓰는 폴더일 수 있으니 건드리지 않는다
        if (_moveFailed)
            return old;
        try
        {
            Directory.Move(old, @new);
            return @new;
        }
        catch (Exception)
        {
            _moveFailed = true;
            return old;
        }
    }

    /// <summary>우리 앱의 settings.json 에만 있는 항목들 (둘 이상 있으면 우리 폴더로 본다)</summary>
    private static readonly string[] OurSettingKeys =
    {
        "download_dir", "filename_template", "auto_update_ytdlp", "embed_thumbnail",
        "sub_mode", "clipboard_autofetch", "audio_tags_default", "max_concurrent",
    };

    public static bool LooksLikeOurs(string folder)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "settings.json")));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return false;
            int n = 0;
            foreach (var k in OurSettingKeys)
                if (doc.RootElement.TryGetProperty(k, out _)) n++;
            return n >= 2;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string BinDir()
    {
        var p = Path.Combine(DataDir(), "bin");
        Directory.CreateDirectory(p);
        return p;
    }

    /// <summary>실행 파일이 있는 폴더.</summary>
    public static string AppRoot() => AppContext.BaseDirectory;

    public static string DefaultDownloadDir()
    {
        var downloads = Path.Combine(Home(), "Downloads");
        if (!Directory.Exists(downloads)) downloads = Home();
        return Path.Combine(downloads, "Acortube");
    }

    /// <summary>임시 파일을 안전하게 바꿔치기하며 저장 (중간에 꺼져도 파일이 깨지지 않게).</summary>
    public static void WriteAtomic(string path, string text)
    {
        var tmp = Path.ChangeExtension(path, ".tmp");
        File.WriteAllText(tmp, text, new System.Text.UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }
}
