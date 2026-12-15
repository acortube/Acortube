using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>재생목록에서 받을 영상 고르기.</summary>
public sealed class PlaylistDialog : DialogWindow
{
    private readonly MediaInfo _info;
    private readonly List<CheckItem> _items;
    private readonly TextBlock _count;
    private readonly TextBox _range;
    private readonly Button _ok;
    public CheckBox MakeFolder { get; }
    public CheckBox Numbering { get; }

    /// <summary>'1-5, 8, 10-' → {1..5, 8, 10..n}. 잘못되면 null.</summary>
    public static HashSet<int>? ParseRanges(string text, int n)
    {
        var picked = new HashSet<int>();
        foreach (var part in text.Replace(" ", "").Split(','))
        {
            if (part.Length == 0) continue;
            int dash = part.IndexOf('-');
            if (dash >= 0)
            {
                var a = part[..dash];
                var b = part[(dash + 1)..];
                int start, end;
                if (a.Length == 0) start = 1;
                else if (!int.TryParse(a, out start)) return null;
                if (b.Length == 0) end = n;
                else if (!int.TryParse(b, out end)) return null;
                if (start > end) (start, end) = (end, start);
                for (int k = Math.Max(1, start); k <= Math.Min(n, end); k++) picked.Add(k);
            }
            else
            {
                if (!int.TryParse(part, out var k)) return null;
                if (k >= 1 && k <= n) picked.Add(k);
            }
        }
        return picked;
    }

    public PlaylistDialog(MediaInfo info, bool makeFolder, bool numbering) : base(T("재생목록에서 선택"), 660, 600)
    {
        _info = info;
        var head = Kit.Text(info.Title, "section", wrap: true);
        _count = Kit.Text("", "muted");
        _range = new TextBox { Watermark = T("범위 선택 (예: 1-10, 15, 20-)"), MinWidth = 220 };
        var tools = new DockPanel { LastChildFill = true };
        var left = Kit.Row(4, Kit.Btn(T("전체 선택"), "ghost", click: () => SetAll(true)),
            Kit.Btn(T("전체 해제"), "ghost", click: () => SetAll(false)));
        DockPanel.SetDock(left, Dock.Left);
        var apply = Kit.Btn(T("범위 적용"), click: ApplyRange);
        DockPanel.SetDock(apply, Dock.Right);
        _range.Margin = new Thickness(12, 0, 8, 0);
        tools.Children.Add(left);
        tools.Children.Add(apply);
        tools.Children.Add(_range);
        _range.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { ApplyRange(); e.Handled = true; } };

        int width = info.Entries.Count.ToString().Length;
        _items = info.Entries.Select((e, i) =>
        {
            var dur = Utils.HumanDuration(e.Duration);
            var text = $"{(i + 1).ToString().PadLeft(width, '0')}.  {e.Title}" + (dur.Length > 0 ? $"   ({dur})" : "");
            if (!e.Available) text += T("   — 볼 수 없음");
            return new CheckItem(e.Id, text, e.Available, e.Available, i + 1);
        }).ToList();
        var list = CheckItem.MakeList(_items, UpdateCount);

        MakeFolder = Kit.Check(T("재생목록 이름으로 폴더 만들기"), makeFolder);
        Numbering = Kit.Check(T("파일 이름 앞에 재생목록 번호 붙이기"), numbering);

        var top = Kit.Col(10, head, _count, tools);
        DockPanel.SetDock(top, Dock.Top);
        var bottom = Kit.Col(6, MakeFolder, Numbering);
        bottom.Margin = new Thickness(0, 10, 0, 0);
        DockPanel.SetDock(bottom, Dock.Bottom);
        list.Margin = new Thickness(0, 10, 0, 0);
        var body = new DockPanel();
        body.Children.Add(top);
        body.Children.Add(bottom);
        body.Children.Add(list);
        SetBody(body);
        _ok = AddOk(T("선택한 영상 받기"));
        AddCancel();
        UpdateCount();
    }

    private IEnumerable<CheckItem> Usable => _items.Where(i => i.Enabled);

    private void SetAll(bool on)
    {
        foreach (var i in Usable) i.Checked = on;
        UpdateCount();
    }

    private void ApplyRange()
    {
        var picked = ParseRanges(_range.Text ?? "", _info.Entries.Count);
        if (picked == null)
        {
            _range.Classes.Add("bad");
            return;
        }
        _range.Classes.Remove("bad");
        foreach (var i in Usable) i.Checked = picked.Contains(i.Index);
        UpdateCount();
    }

    private void UpdateCount()
    {
        int n = Usable.Count(i => i.Checked);
        _count.Text = T("전체 {total}개 중 {n}개 선택", ("total", _info.Entries.Count), ("n", n));
        if (_ok == null) return;
        _ok.IsEnabled = n > 0;
        _ok.Content = n > 0 ? T("선택한 {n}개 받기", ("n", n)) : T("선택한 영상 받기");
    }

    /// <summary>(번호, 영상) 목록</summary>
    public List<(int Index, Entry Entry)> Selected() =>
        Usable.Where(i => i.Checked).Select(i => (i.Index, _info.Entries[i.Index - 1])).ToList();
}
