using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Acortube.Core;

/// <summary>
/// 프로그램이 두 개 켜지지 않게: 이미 켜져 있으면 그 창을 앞으로 가져온다.
/// acortube:// 링크로 켜졌으면 영상 주소도 넘긴다 ("open\n주소").
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>다른 실행이 창을 띄우라고 함. 인수는 넘겨받은 영상 주소 (없으면 null).</summary>
    public event Action<string?>? Activated;
    private const int MaxMessage = 16 * 1024;
    private readonly CancellationTokenSource _cts = new();

    /// <summary>사용자/데이터 폴더마다 다른 이름 (다른 계정끼리는 서로 막지 않음)</summary>
    public static string ServerName()
    {
        var digest = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(Paths.DataDir()))).ToLowerInvariant()[..12];
        return $"Acortube-{digest}";
    }

    /// <summary>이미 실행 중인 Acortube가 있으면 창을 띄우라고(주소가 있으면 그 주소도) 알리고 true.</summary>
    public static bool NotifyRunningInstance(string? url = null)
    {
        try
        {
            using var c = new NamedPipeClientStream(".", ServerName(), PipeDirection.Out);
            c.Connect(500);
            var msg = Encoding.UTF8.GetBytes(Message(url));
            c.Write(msg, 0, msg.Length);
            c.Flush();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static string Message(string? url) => string.IsNullOrEmpty(url) ? "activate" : "open\n" + url;

    /// <summary>받은 메시지에서 영상 주소 (그냥 창 띄우기면 null). 이상한 주소는 버린다.</summary>
    public static string? UrlFromMessage(string? msg)
    {
        if (msg == null || !msg.StartsWith("open\n", StringComparison.Ordinal)) return null;
        var url = msg[5..].Trim();
        return Utils.IsUrl(url) ? url : null;
    }

    public void Start()
    {
        var name = ServerName();
        _ = Task.Run(async () =>
        {
            bool cleaned = false;
            while (!_cts.IsCancellationRequested)
            {
                NamedPipeServerStream server;
                try
                {
                    server = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                }
                catch (IOException) when (!cleaned && !OperatingSystem.IsWindows())
                {
                    // 비정상 종료로 남은 소켓 파일 정리 후 재시도 (맥)
                    cleaned = true;
                    try { File.Delete(Path.Combine(Path.GetTempPath(), "CoreFxPipe_" + name)); } catch (Exception) { }
                    continue;
                }
                catch (Exception)
                {
                    return;
                }
                using (server)
                {
                    try
                    {
                        await server.WaitForConnectionAsync(_cts.Token);
                        string? msg = null;
                        try { msg = await ReadAllAsync(server, _cts.Token).WaitAsync(TimeSpan.FromSeconds(2)); }
                        catch (Exception) { }
                        Activated?.Invoke(UrlFromMessage(msg));
                    }
                    catch (OperationCanceledException) { return; }
                    catch (Exception) { await Task.Delay(200); }
                }
            }
        });
    }

    private static async Task<string> ReadAllAsync(Stream s, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buf = new byte[4096];
        int n;
        while (ms.Length < MaxMessage && (n = await s.ReadAsync(buf, ct)) > 0)
            ms.Write(buf, 0, n);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public void Dispose() => _cts.Cancel();
}
