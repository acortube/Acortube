using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>다운로드 기록 탭.</summary>
public sealed class HistoryView : DockPanel
{
    private readonly History _history;
    private readonly TextBlock _count;
    private readonly TableView<HistoryItem> _table;
    public event Action<string>? RedownloadRequested;

    public HistoryView(History history)
    {
        _history = history;
        Margin = new Thickness(0, 8, 0, 0);
        _count = Kit.Text("", "muted");
        var clear = Kit.Btn(T("기록 모두 지우기"), "ghost", click: Clear);
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(clear, Dock.Right);
        top.Children.Add(clear);
        top.Children.Add(_count);
        DockPanel.SetDock(top, Dock.Top);
        Children.Add(top);

        _table = new TableView<HistoryItem>("*,Auto,Auto,Auto",
            new[] { T("제목"), T("형식"), T("결과"), T("날짜") }, rec =>
            {
                var title = new TextBlock { Text = rec.Title, TextTrimming = TextTrimming.CharacterEllipsis };
                ToolTip.SetTip(title, FirstNonEmpty(rec.FilePath, rec.Error, rec.Url));
                var result = new TextBlock { Text = rec.Ok ? T("완료") : T("실패") };
                if (!rec.Ok)
                {
                    result.Foreground = Look.Brush(Look.Danger);
                    ToolTip.SetTip(result, rec.Error);
                }
                var when = Utils.ParseIso(rec.Time)?.ToString("MM-dd HH:mm") ?? "";
                return new Control[]
                {
                    title, new TextBlock { Text = rec.Summary, Foreground = Look.Brush(Look.Muted), MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis },
                    result, new TextBlock { Text = when, Foreground = Look.Brush(Look.Muted) },
                };
            });
        _table.RowDoubleClicked += Open;
        _table.RowContextRequested += Menu;
        Children.Add(_table);
        Reload();
    }

    private static string FirstNonEmpty(params string[] v) => v.FirstOrDefault(x => !string.IsNullOrEmpty(x)) ?? "";

    public void Reload()
    {
        _table.SetItems(_history.Items);
        _count.Text = T("최근 기록 {len}개 · 두 번 클릭하면 파일이 열려요", ("len", _history.Items.Count));
    }

    private Window? Owner => TopLevel.GetTopLevel(this) as Window;

    private async void Open(HistoryItem rec)
    {
        if (!string.IsNullOrEmpty(rec.FilePath) && File.Exists(rec.FilePath)) Utils.OpenWithShell(rec.FilePath);
        else if (rec.Ok && Owner != null) await MessageBox.Info(Owner, T("파일 없음"), T("파일이 옮겨졌거나 삭제됐어요."));
    }

    private void Menu(HistoryItem rec, Control anchor)
    {
        bool exists = !string.IsNullOrEmpty(rec.FilePath) && File.Exists(rec.FilePath);
        Kit.ShowMenu(anchor, new (string?, Action?, bool)[]
        {
            (T("파일 열기"), () => Open(rec), exists),
            (T("폴더에서 보기"), () => Utils.RevealInExplorer(rec.FilePath), exists),
            (null, null, true),
            (T("다시 받기"), () => RedownloadRequested?.Invoke(rec.Url), true),
            (T("주소 복사"), () => _ = Kit.CopyText(this, rec.Url), true),
            (null, null, true),
            (T("기록에서 지우기"), () => { _history.Remove(rec); Reload(); }, true),
        }, PlacementMode.Pointer);
    }

    private async void Clear()
    {
        if (_history.Items.Count == 0 || Owner == null) return;
        if (await MessageBox.Ask(Owner, T("기록 지우기"), T("다운로드 기록을 모두 지울까요? (파일은 지워지지 않아요)")))
        {
            _history.Clear();
            Reload();
        }
    }
}
