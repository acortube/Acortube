using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace Acortube.Core;

/// <summary>프로그램이 두 개 켜지지 않게: 이미 켜져 있으면 그 창을 앞으로 가져온다.</summary>
public sealed class SingleInstance : IDisposable
{
    public event Action? Activated;
    private readonly CancellationTokenSource _cts = new();

    /// <summary>사용자/데이터 폴더마다 다른 이름 (다른 계정끼리는 서로 막지 않음)</summary>
    public static string ServerName()
    {
        var digest = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(Paths.DataDir()))).ToLowerInvariant()[..12];
        return $"Acortube-{digest}";
    }

    /// <summary>이미 실행 중인 Acortube가 있으면 창을 띄우라고 알리고 true.</summary>
    public static bool NotifyRunningInstance()
    {
        try
        {
            using var c = new NamedPipeClientStream(".", ServerName(), PipeDirection.Out);
            c.Connect(500);
            var msg = Encoding.UTF8.GetBytes("activate");
            c.Write(msg, 0, msg.Length);
            c.Flush();
            return true;
        }
        catch (Exception)
        {
            return false;
        }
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
                        var buf = new byte[64];
                        try { await server.ReadAsync(buf, _cts.Token).AsTask().WaitAsync(TimeSpan.FromSeconds(2)); }
                        catch (Exception) { }
                        Activated?.Invoke();
                    }
                    catch (OperationCanceledException) { return; }
                    catch (Exception) { await Task.Delay(200); }
                }
            }
        });
    }

    public void Dispose() => _cts.Cancel();
}
