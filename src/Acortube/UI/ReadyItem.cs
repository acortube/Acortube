using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>목록에 올라가는 '받을 영상' 카드: 링크를 불러오면 정보가 나타나고, 카드의 버튼으로 바로 받는다.</summary>
public sealed class ReadyItem : Border
{
    public MediaInfo Info { get; }
    public string Url { get; }
    public bool Alive { get; set; } = true;

    // 이 영상에만 적용되는 설정 (위쪽 바의 자막/더빙·태그 칩이 편집하는 대상)
    public List<string> SubLangs { get; set; } = new();
    public bool SubAuto { get; set; }
    public string DubLang { get; set; } = "";
    public TagState TagState { get; set; } = new();
    public TagState VTagState { get; set; } = new();

    public event Action<ReadyItem>? DownloadRequested;
    public event Action<ReadyItem>? RemoveRequested;
    public event Action<ReadyItem>? SelectRequested;
    public event Action<ReadyItem>? LoadPlaylistRequested;
    public event Action<ReadyItem>? SubscribeRequested;

    private readonly Border _thumb;
    private readonly TextBlock _est, _notice;
    private readonly Button _download, _loadPlaylist, _subscribe;
    private readonly WrapPanel _metaRow;

    public ReadyItem(MediaInfo info, string url, Func<string, bool>? isSubscribed = null)
    {
        Info = info;
        Url = url;
        Classes.Add("ready");
        Padding = new Thickness(14);

        _thumb = new Border { Width = 160, Height = 90, VerticalAlignment = VerticalAlignment.Top };
        _thumb.Classes.Add("thumb");
        _thumb.Child = new TextBlock { Text = T("미리보기"), Foreground = Look.Brush(Look.Muted), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

        var title = new TextBlock
        {
            Text = info.Title, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
            MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(title, info.Title);
        _metaRow = new WrapPanel { Orientation = Orientation.Horizontal };
        _notice = Kit.Text("", "notice", wrap: true);
        _notice.IsVisible = false;
        _loadPlaylist = Kit.Btn(T("이 주소의 재생목록 전체 불러오기 →"), "link", click: () => LoadPlaylistRequested?.Invoke(this));
        _loadPlaylist.IsVisible = false;
        _loadPlaylist.HorizontalAlignment = HorizontalAlignment.Left;
        var col = new StackPanel { Spacing = 8, Children = { title, _metaRow, _notice, _loadPlaylist } };

        var close = Kit.IconBtn("close", T("목록에서 지우기"), () => RemoveRequested?.Invoke(this), Look.Muted, 14, 28);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.VerticalAlignment = VerticalAlignment.Top;
        _est = Kit.Text("", "muted");
        _est.HorizontalAlignment = HorizontalAlignment.Right;
        _download = Kit.IconTextBtn("download", T("다운로드"), "primary", "#ffffff", 18);
        _download.MinWidth = 150;
        _download.MinHeight = 40;
        _download.Click += (_, _) => DownloadRequested?.Invoke(this);
        // 채널·재생목록이면 구독(자동 백업) 버튼
        _subscribe = Kit.Btn(T("구독하기 (새 영상 자동 받기)"), "ghost", T("새 영상이 올라오면 지금 설정으로 자동으로 받아요."),
            () => SubscribeRequested?.Invoke(this));
        _subscribe.IsVisible = SubscribeUrl() != null;
        _subscribe.HorizontalAlignment = HorizontalAlignment.Right;
        var right = new DockPanel { MinWidth = 160 };
        DockPanel.SetDock(close, Dock.Top);
        right.Children.Add(close);
        var bottomRight = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom, Children = { _est, _download, _subscribe } };
        right.Children.Add(bottomRight);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 16 };
        grid.Children.Add(_thumb);
        Grid.SetColumn(col, 1);
        grid.Children.Add(col);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        Child = grid;

        Fill(info);
        if (isSubscribed != null) UpdateSubscribed(isSubscribed);
        _ = LoadThumb();
        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) SelectRequested?.Invoke(this);
        };
    }

    private void Fill(MediaInfo info)
    {
        var bits = new List<(string, bool)>();
        if (info.Kind == "playlist")
        {
            int nOk = info.Entries.Count(e => e.Available);
            bits.Add((T("재생목록"), false));
            if (info.Uploader.Length > 0) bits.Add((info.Uploader, false));
            bits.Add((T("영상 {len}개", ("len", info.Entries.Count)), false));
            SetDownloadText(T("재생목록에서 선택… ({n_ok})", ("n_ok", nOk)));
            if (nOk < info.Entries.Count)
            {
                _notice.Text = T("비공개·삭제된 영상 {v}개는 건너뛰어요.", ("v", info.Entries.Count - nOk));
                _notice.IsVisible = true;
            }
        }
        else
        {
            if (info.Uploader.Length > 0) bits.Add((info.Uploader, false));
            if (info.Heights.Count > 0) bits.Add((T("최대 {height_label}", ("height_label", DownloadOptions.HeightLabel(info.Heights[0]))), true));
            if (info.Subtitles.Count > 0) bits.Add((T("자막 {len}개", ("len", info.Subtitles.Count)), false));
            if (info.Dubs.Count > 1) bits.Add((T("더빙 {len}개", ("len", info.Dubs.Count)), false));
            if (info.IsLive)
            {
                _notice.Text = T("라이브 방송이나 예정된 최초 공개는 받을 수 없어요. 방송이 끝난 뒤 다시 시도해 주세요.");
                _notice.IsVisible = true;
            }
            if (Utils.HasPlaylistParam(Url)) _loadPlaylist.IsVisible = true;
        }
        foreach (var (text, accent) in bits)
        {
            var pill = new Border { Child = new TextBlock { Text = text }, Margin = new Thickness(0, 0, 6, 4) };
            pill.Classes.Add(accent ? "pillAccent" : "pill");
            _metaRow.Children.Add(pill);
        }
        _download.IsEnabled = CanDownload();
    }

    private void SetDownloadText(string text)
    {
        if (_download.Content is StackPanel sp && sp.Children.LastOrDefault() is TextBlock tb) tb.Text = text;
    }

    /// <summary>구독할 수 있는 주소 (채널·재생목록), 아니면 null.</summary>
    public string? SubscribeUrl()
    {
        foreach (var u in new[] { Info.Url, Url })
            if (!string.IsNullOrEmpty(u) && SubCore.ClassifyUrl(u).Kind != null) return u;
        return null;
    }

    /// <summary>이미 구독 중이면 버튼을 '구독 중'으로.</summary>
    public void UpdateSubscribed(Func<string, bool> isSubscribed)
    {
        var u = SubscribeUrl();
        if (u == null) return;
        bool on = isSubscribed(u);
        _subscribe.Content = on ? T("이미 구독 중이에요") : T("구독하기 (새 영상 자동 받기)");
        _subscribe.IsEnabled = !on;
    }

    public bool CanDownload() =>
        Info.Kind == "playlist" ? Info.Entries.Any(e => e.Available) : !Info.IsLive;

    private async Task LoadThumb()
    {
        var bmp = await ThumbLoader.Load(Info.Thumbnail);
        if (!Alive || bmp == null) return;
        var g = new Grid();
        g.Children.Add(new Image { Source = bmp, Stretch = Stretch.UniformToFill });
        if (Info.Kind == "video" && Info.Duration is > 0)
        {
            var badge = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1), Margin = new Thickness(5),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = Utils.HumanDuration(Info.Duration), Foreground = Brushes.White, FontSize = 11 },
            };
            g.Children.Add(badge);
        }
        _thumb.Child = g;
    }

    public void UpdateEstimate(string mode, int height)
    {
        if (Info.Kind == "playlist")
        {
            _est.Text = T("받을 수 있는 영상 {n}개", ("n", Info.Entries.Count(e => e.Available)));
            return;
        }
        var size = mode == "audio" ? Info.EstimatedSize(0, "audio") : Info.EstimatedSize(height);
        _est.Text = size is > 0 ? T("예상 크기 ≈ {human_size}", ("human_size", Utils.HumanSize(size))) : "";
    }

    public void SetSelected(bool on)
    {
        if (on) Classes.Add("selected"); else Classes.Remove("selected");
    }
}
