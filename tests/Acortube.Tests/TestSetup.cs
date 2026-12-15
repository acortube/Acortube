using System.Runtime.CompilerServices;

namespace Acortube.Tests;

/// <summary>모든 테스트가 진짜 사용자 폴더를 건드리지 않게, 임시 데이터 폴더와 한국어로 시작한다.</summary>
internal static class TestSetup
{
    [ModuleInitializer]
    internal static void Init()
    {
        var home = Path.Combine(Path.GetTempPath(), "acortube-test-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(home);
        Environment.SetEnvironmentVariable("TUBEGET_HOME", home);
        Environment.SetEnvironmentVariable("TUBEGET_LANG", "ko");
        I18n.SetLanguage("ko");
    }

    /// <summary>저장소 맨 위 폴더 (Directory.Build.props 가 있는 곳)</summary>
    public static string RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "Directory.Build.props"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("저장소 폴더를 찾지 못했어요");
    }

    public static string TempDir()
    {
        var p = Path.Combine(Path.GetTempPath(), "acortube-t-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(p);
        return p;
    }
}

/// <summary>언어를 바꾸거나 환경 변수를 쓰는 테스트는 동시에 돌지 않게 한 묶음으로.</summary>
[CollectionDefinition("global", DisableParallelization = true)]
public sealed class GlobalCollection;
