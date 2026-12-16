using System.Text.RegularExpressions;
using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>메인 창: 동작.</summary>
public sealed partial class MainWindow
{
    private static readonly Regex ChannelRe = new(@"youtube\.com/(?:@[^/?#]+|channel/[^/?#]+|c/[^/?#]+|user/[^/?#]+)/?(?:[?#].*)?$", RegexOptions.IgnoreCase);

    private readonly Settings _settings;
    private readonly History _history;
    private Deps _deps = new();
    private bool _depsReady;
    private MediaInfo? _info;
    private string _infoUrl = "";
    private readonly List<ReadyItem> _ready = new();
    private ReadyItem? _sel;
    private string _lastClip = "";
    private bool _channelRetry;
    private bool _closing;
    private string _lastFetchLog = "";
    private List<string> _subLangs = new();     // 지금 영상에서 고른 자막
    private bool _subAuto;
    private string _dubLang = "";               // 지금 영상에서 고른 더빙(음성 언어)
    private TagState _tagState = new();         // 음원 태그 (영상마다)
    private TagState _vtagState = new();        // 영상(MP4 등) 태그 (영상마다)
    private bool _autoPending;                  // '바로 받기'로 불러온 링크인지
    private bool _setupPending;                 // 불러오면 설정 창을 띄울지 ('바로 받기' 끔)
    private bool _setupOpen;                    // 받기 전 설정 창이 떠 있는지
    private readonly Queue<string> _links = new();   // acortube:// 로 받은 주소 (차례로 불러온다)
    private DispatcherTimer? _linkTimer;
    private bool _panelOpen;
    private bool _loadingUi;
    private string _filter = "all";
    private readonly InfoFetcher _fetcher = new();
    private readonly QueueManager _queue;
    private readonly Dictionary<string, QueueItem> _itemWidgets = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private readonly SubscriptionStore _subs;
    private readonly SubscriptionChecker _subChecker;
    private readonly DispatcherTimer _subTimer = new() { Interval = TimeSpan.FromSeconds(60) };
    private bool _quitRequested;
    private bool _trayHintShown;
    private bool _closeConfirmed;
    private bool _depsDialogOpen;

    /// <summary>트레이 아이콘이 있는지 (App 이 알려준다)</summary>
    public bool HasTray { get; set; }
    /// <summary>완전히 끝낼 때 App 이 할 일</summary>
    public Action? ShutdownApp { get; set; }

    public MainWindow()
    {
        AvaloniaSynchronizationContext.InstallIfNeeded();
        _settings = Settings.Load();
        _history = new History();
        _queue = new QueueManager(() => _depsReady ? _deps : null, _settings.MaxConcurrent);
        _queue.SetPaused(true);   // 도구 확인이 끝나면 시작
        _queue.JobAdded += OnJobAdded;
        _queue.JobRemoved += OnJobRemoved;
        _queue.JobFinished += OnJobFinished;
        _queue.CountsChanged += UpdateCounts;
        _queue.AllDone += OnAllDone;
        _queue.JobAdded += _ => ScheduleSave();
        _queue.JobRemoved += _ => ScheduleSave();
        _queue.JobFinished += _ => ScheduleSave();
        _queue.CountsChanged += ScheduleSave;
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveQueue(); };

        // 구독 (자동 백업)
        _subs = new SubscriptionStore();
        _subChecker = new SubscriptionChecker(_subs, () => _depsReady ? _deps : null, () => _settings.CookiesBrowser);
        _subChecker.Found += OnSubFound;
        _subTimer.Tick += (_, _) => MaybeCheckSubs();

        BuildUi();
        ApplySettingsToUi();
        SelectReady(null, store: false);
        UpdateCounts();
        RestoreQueue();
        Activated += (_, _) =>
        {
            if (_depsReady) DispatcherTimer.RunOnce(MaybePasteClipboard, TimeSpan.FromMilliseconds(150));
        };
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        Opened += (_, _) =>
        {
            DepInstaller.CleanupOldFiles();
            CheckDeps(initial: true);
        };
    }

    /// <summary>
    /// acortube:// 링크(브라우저 확장 등)로 받은 주소. 창을 띄우고, 도구 확인·다른 불러오기·설정 창이
    /// 끝나면 차례로 불러온다. '바로 받기'가 켜져 있으면 바로 받고, 꺼져 있으면 설정 창이 뜬다.
    /// </summary>
    public void OpenLink(string url)
    {
        RaiseWindow();
        _links.Enqueue(url);
        _lastClip = url;   // 같은 주소가 클립보드에 있어도 두 번 불러오지 않게
        if (_linkTimer == null)
        {
            _linkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _linkTimer.Tick += (_, _) => PumpLinks();
        }
        PumpLinks();
    }

    private void PumpLinks()
    {
        if (_links.Count == 0)
        {
            _linkTimer?.Stop();
            return;
        }
        if (_closing || !_depsReady || _linkRunning || _fetcher.Busy || _setupOpen)
        {
            _linkTimer?.Start();   // 지금은 바빠서 조금 뒤에 다시
            return;
        }
        _linkTimer?.Stop();
        RunLink(_links.Dequeue());
    }

    private bool _linkRunning;

    private async void RunLink(string url)
    {
        _linkRunning = true;
        try
        {
            _urlEdit.Text = url;
            SetPending();
            await FetchAsync();
        }
        catch (Exception)
        {
            // 불러오기 실패는 FetchAsync 안에서 이미 알린다
        }
        finally
        {
            _linkRunning = false;
            if (_links.Count > 0) _linkTimer?.Start();
        }
    }

    public void RaiseWindow()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;   // 다른 창 뒤에 숨지 않게 잠깐 맨 위로
        Topmost = false;
    }

    // ==================================================================
    // 설정 ↔ UI
    // ==================================================================
    private string ModeValue => (_mode.SelectedData as string) ?? "video";

    private void ApplySettingsToUi()
    {
        var s = _settings;
        _loadingUi = true;
        _mode.Select(s.Mode);
        _autoToggle.IsChecked = s.AutoDownload;
        UpdateToolbarMode();
        UpdateDestChip();
        FillFormatCombo();
        FillQualityCombo();
        UpdateModeEnabled();
        _loadingUi = false;
        _queue.SetMaxConcurrent(s.MaxConcurrent);
    }

    private void FillFormatCombo()
    {
        _fmt.Clear();
        if (ModeValue == "audio")
        {
            foreach (var (key, label) in DownloadOptions.AudioFormats) _fmt.Add(label, key, label.Split(' ')[0]);
            _fmt.Select(_settings.AudioFormat);
        }
        else
        {
            foreach (var c in DownloadOptions.VideoContainers) _fmt.Add(c.ToUpperInvariant(), c);
            _fmt.Select(_settings.Container);
        }
    }

    private void FillQualityCombo()
    {
        _quality.Clear();
        if (ModeValue == "audio")
        {
            FillAudioQuality();
            return;
        }
        _lQuality.Text = T("화질");
        _quality.IsEnabled = true;
        ToolTip.SetTip(_quality, null);
        var info = _info;
        bool isVideo = info is { Kind: "video" };
        var heights = isVideo && info!.Heights.Count > 0 ? info.Heights : DownloadOptions.HeightChoices.ToList();
        var bestSize = isVideo ? info!.EstimatedSize(0) : null;
        _quality.Add(T("최고 화질") + (bestSize is > 0 ? $"  ≈ {Utils.HumanSize(bestSize)}" : ""), 0, T("최고"));
        foreach (var h in heights)
        {
            var size = isVideo ? info!.EstimatedSize(h) : null;
            var label = DownloadOptions.HeightLabel(h);
            if (isVideo && size is > 0) label += $"  ≈ {Utils.HumanSize(size)}";
            else if (!isVideo) label = T("최대 {label}", ("label", label));
            _quality.Add(label, h, DownloadOptions.HeightLabel(h).Split(' ')[0]);
        }
        int want = _settings.MaxHeight;
        int idx = _quality.FindData(want);
        if (idx < 0 && want > 0)
        {
            // 원하는 화질이 없으면 그보다 낮은 것 중 가장 높은 화질
            var lower = heights.Where(h => h <= want).ToList();
            idx = lower.Count > 0 ? _quality.FindData(lower.Max()) : 0;
        }
        _quality.SelectedIndex = Math.Max(0, idx);
    }

    /// <summary>음원일 때는 같은 칸이 '음질'이 된다.</summary>
    private void FillAudioQuality()
    {
        _lQuality.Text = T("음질");
        foreach (var (key, label) in DownloadOptions.AudioQualities)
            _quality.Add(label, key, key == "0" ? T("최고") : label.Replace(" kbps", "k"));
        _quality.Select(string.IsNullOrEmpty(_settings.AudioQuality) ? "0" : _settings.AudioQuality);
        bool lossy = DownloadOptions.LossyAudio.Contains(_settings.AudioFormat);
        // FLAC·WAV·원본은 음질을 고를 게 없다
        _quality.IsEnabled = lossy;
        ToolTip.SetTip(_quality, lossy ? null : T("무손실·원본 형식은 음질을 고르지 않아요"));
    }

    private void UpdateModeEnabled()
    {
        UpdateTagsButton();
        UpdateSubsButton();
        UpdateEstimate();
    }

    private void OnModeChanged()
    {
        _settings.Mode = ModeValue;
        _settings.Save();
        FillFormatCombo();
        FillQualityCombo();
        UpdateModeEnabled();
    }

    private void OnOptionChanged(ChipSelect sender)
    {
        if (_loadingUi) return;
        var s = _settings;
        if (ModeValue == "audio")
        {
            var fmt = (_fmt.SelectedData as string) ?? "mp3";
            if (sender == _quality) s.AudioQuality = (_quality.SelectedData as string) ?? "0";
            s.AudioFormat = fmt;
            s.Save();
            if (sender == _fmt) FillQualityCombo();   // 무손실 형식이면 음질 칸을 끈다
        }
        else
        {
            s.Container = (_fmt.SelectedData as string) ?? "mp4";
            s.MaxHeight = _quality.SelectedData is int h ? h : 0;
            s.Save();
        }
        UpdateEstimate();
    }

    /// <summary>영상 화질 (음원 모드에서는 화질 칸이 음질이라 저장된 값을 쓴다).</summary>
    private int VideoHeight() =>
        ModeValue == "audio" ? _settings.MaxHeight : (_quality.SelectedData is int h ? h : 0);

    private void UpdateEstimate()
    {
        var mode = ModeValue;
        var height = VideoHeight();
        foreach (var r in _ready) r.UpdateEstimate(mode, height);
    }

    // ==================================================================
    // 도구 확인 / 업데이트
    // ==================================================================
    private async void CheckDeps(bool initial)
    {
        var deps = await Task.Run(Deps.CheckAll);
        if (_closing) return;
        SetDeps(deps);
        if (initial && deps.YtDlp.Ok && deps.YtDlp.Managed && _settings.AutoUpdateYtdlp && UpdateDue())
        {
            AutoUpdate();
            return;
        }
        _queue.SetPaused(false);
        if (initial)
        {
            var missing = deps.MissingRequired();
            if (missing.Count > 0)
                OpenDepsDialog(T("처음 사용하려면 도구가 필요해요: ") + string.Join(", ", missing)
                               + T("\n[없는 도구 설치]를 누르면 자동으로 받아요 (약 200MB, 한 번만 받으면 돼요)."));
            else
                MaybePasteClipboard();
        }
    }

    private void SetDeps(Deps deps)
    {
        _deps = deps;
        _depsReady = true;
        if (!_subTimer.IsEnabled)
        {
            // 구독 자동 확인: 도구가 준비되면 시작 (켜고 잠시 뒤 한 번, 그 뒤로 1분마다 '때가 됐는지' 확인)
            _subTimer.Start();
            DispatcherTimer.RunOnce(MaybeCheckSubs, TimeSpan.FromSeconds(20));
        }
        _queue.SetPaused(_queue.Paused);   // 도구가 새로 설치됐으면 대기 중인 작업 시작
        var missing = deps.MissingRequired();
        if (missing.Count > 0)
        {
            _depsBtn.Content = T("⚠ 필요한 도구 없음: ") + string.Join(", ", missing);
            _depsBtn.Foreground = Look.Brush(Look.Warning);
            _bTools.Content = Icons.Make("info", Look.Warning, 22);
            ToolTip.SetTip(_bTools, T("도구 상태 · 필요한 도구가 없어요: ") + string.Join(", ", missing));
        }
        else
        {
            var js = deps.Js?.Name ?? "";
            _depsBtn.Content = Look.Glyphs($"yt-dlp {deps.YtDlp.Version} · ffmpeg ✔ · {js} ✔");
            _depsBtn.ClearValue(ForegroundProperty);
            _bTools.Content = Icons.Make("info", Look.Icon, 22);
            ToolTip.SetTip(_bTools, Look.Glyphs(T("도구 상태 · yt-dlp {version} · ffmpeg ✔ · {js} ✔", ("version", deps.YtDlp.Version), ("js", js))));
        }
        if (_statusMsg.Text == T("도구 확인 중…")) _statusMsg.Text = T("준비됐어요");
    }

    /// <summary>yt-dlp 업데이트 확인은 하루에 한 번만.</summary>
    private bool UpdateDue()
    {
        var last = Utils.ParseIso(_settings.LastUpdateCheck);
        if (last == null) return true;
        return DateTime.Now - last.Value >= TimeSpan.FromHours(24) || last.Value > DateTime.Now;
    }

    private async void AutoUpdate()
    {
        _statusMsg.Text = T("yt-dlp 업데이트 확인 중…");
        var (ok, last) = await YtdlpUpdater.RunAsync(_deps.YtDlp.Path!);
        if (_closing) return;
        if (ok)
        {
            _settings.LastUpdateCheck = Utils.NowIso();
            _settings.Save();
        }
        if (ok && last.Contains("Updated yt-dlp"))
        {
            _statusMsg.Text = T("yt-dlp를 최신 버전으로 업데이트했어요");
            CheckDeps(initial: false);
        }
        else if (ok) _statusMsg.Text = T("yt-dlp가 최신 버전이에요");
        else _statusMsg.Text = T("yt-dlp 업데이트 확인 실패 (인터넷 연결 확인)");
        _queue.SetPaused(false);
        var missing = _deps.MissingRequired();
        if (missing.Count > 0) OpenDepsDialog(T("필요한 도구가 없어요: ") + string.Join(", ", missing));
        else MaybePasteClipboard();
    }

    private async Task OpenDepsDialogAsync(string intro = "")
    {
        if (_depsDialogOpen) return;
        _depsDialogOpen = true;
        if (!IsVisible) RaiseWindow();
        var dlg = new DepsDialog(_depsReady ? _deps : null, intro);
        dlg.DepsChanged += SetDeps;
        if (!_depsReady) dlg.Recheck();
        _queue.SetPaused(true);   // 설치/업데이트 중 실행 파일이 바뀌지 않게
        await dlg.ShowFor(this);
        _depsDialogOpen = false;
        _queue.SetPaused(false);
    }

    private void OpenDepsDialog(string intro = "") => _ = OpenDepsDialogAsync(intro);

    private void OpenAbout() => _ = new AboutDialog(_depsReady ? _deps : null).ShowFor(this);

    private async void OpenSettings()
    {
        var dlg = new SettingsDialog(_settings);
        if (!await dlg.ShowFor(this)) return;
        ApplySettingsToUi();
        _statusMsg.Text = T("설정을 저장했어요");
        if (Resolve(_settings.Language) != Current)
            await MessageBox.Info(this, T("언어 / Language"), T("언어는 프로그램을 다시 시작하면 바뀌어요."));
    }

    // ==================================================================
    // 정보 불러오기
    // ==================================================================
    private async Task<string> ClipboardText()
    {
        try
        {
            var cb = Clipboard;
            return cb == null ? "" : (await cb.TryGetTextAsync() ?? "").Trim();
        }
        catch (Exception)
        {
            return "";
        }
    }

    /// <summary>[링크 붙여넣기] - 클립보드의 주소로 바로 불러오기.</summary>
    private async void Paste()
    {
        var text = await ClipboardText();
        var first = text.Length > 0 ? text.Split('\n')[0].Trim() : "";
        if (first.Length > 0 && Utils.IsUrl(first))
        {
            _urlEdit.Text = first;
            SetPending();
            Fetch();
        }
        else
        {
            _toasts.Show("warn", T("클립보드에 링크가 없어요"), T("주소를 복사한 뒤 다시 눌러 주세요. (직접 입력하려면 Ctrl+L)"));
        }
    }

    private void FetchClicked()
    {
        SetPending();
        Fetch();
    }

    private bool AutoOn => _autoToggle.IsChecked == true;

    /// <summary>사용자가 직접 넣은 링크: 켜져 있으면 바로 받고, 꺼져 있으면 설정 창을 띄운다.</summary>
    private void SetPending()
    {
        _autoPending = AutoOn;
        _setupPending = !AutoOn;
    }

    private void OnAutoToggled()
    {
        UpdateToolbarMode();
        if (_loadingUi) return;
        bool on = AutoOn;
        _settings.AutoDownload = on;
        _settings.Save();
        _statusMsg.Text = on ? T("바로 받기 켬 - 링크를 붙여넣으면 위 설정으로 바로 받아요")
            : T("바로 받기 끔 - 링크를 붙여넣으면 받기 전에 설정 창이 떠요");
    }

    private void UpdateToolbarMode()
    {
        bool on = AutoOn;
        _fmtGroup.IsVisible = on;
    }

    private void OpenPanel(bool focus = false)
    {
        _panelOpen = true;
        UpdatePanelState();
        if (focus)
        {
            _urlEdit.Focus();
            _urlEdit.SelectAll();
        }
    }

    private void ClosePanel()
    {
        if (_fetcher.Busy)
        {
            _fetcher.Abort();
            FetchUiIdle();
        }
        _autoPending = false;
        _setupPending = false;
        _panelOpen = false;
        _urlEdit.Text = "";
        ShowNotice("");
        UpdatePanelState();
    }

    private void UpdatePanelState()
    {
        bool hasNotice = !string.IsNullOrEmpty(_vNotice.Text);
        _panel.IsVisible = _panelOpen;
        _noticeBox.IsVisible = hasNotice || _bFetchLog.IsVisible;
    }

    public async void Fetch(bool forcePlaylist = false) => await FetchAsync(forcePlaylist);

    /// <summary>불러오기부터 설정 창·바로 받기까지 끝나면 완료되는 Task.</summary>
    private async Task FetchAsync(bool forcePlaylist = false)
    {
        var url = (_urlEdit.Text ?? "").Trim();
        if (url.Length == 0)
        {
            OpenPanel(true);
            return;
        }
        if (!Utils.IsUrl(url))
        {
            if (Regex.IsMatch(url, @"^[\w-]{11}$"))   // 영상 ID 만 넣은 경우
            {
                url = $"https://www.youtube.com/watch?v={url}";
                _urlEdit.Text = url;
            }
            else
            {
                ReportError(T("올바른 주소가 아니에요. https:// 로 시작하는 주소를 넣어 주세요."));
                return;
            }
        }
        if (!_depsReady)
        {
            _statusMsg.Text = T("도구 확인이 끝나면 다시 눌러 주세요");
            return;
        }
        if (!_deps.YtDlp.Ok)
        {
            await OpenDepsDialogAsync(T("영상 정보를 불러오려면 yt-dlp가 필요해요."));
            if (!_deps.YtDlp.Ok) return;
        }
        bool playlist = forcePlaylist || (_settings.PreferPlaylist && Utils.HasPlaylistParam(url))
                        || (Utils.HasPlaylistParam(url) && !Utils.HasVideoParam(url));
        if (!forcePlaylist) _channelRetry = false;
        _bFetch.IsEnabled = false;
        _bFetch.Content = T("불러오는 중…");
        _fetchBar.IsVisible = true;
        _statusMsg.Text = T("영상 정보를 불러오는 중… (Esc로 취소)");
        var res = await _fetcher.FetchAsync(url, _deps, playlist, _settings.CookiesBrowser);
        if (res == null || _closing) return;   // 취소됨
        if (res.Info != null) await OnInfo(res.Info, res.Url);
        else OnInfoFailed(res.Error ?? "", res.Log);
    }

    private void Escape()
    {
        if (_fetcher.Busy)
        {
            _fetcher.Abort();
            FetchUiIdle();
            _statusMsg.Text = T("불러오기를 취소했어요");
        }
        else if (_panelOpen) ClosePanel();
    }

    private void FetchUiIdle()
    {
        _bFetch.IsEnabled = true;
        _bFetch.Content = T("불러오기");
        _fetchBar.IsVisible = false;
    }

    private async Task OnInfo(MediaInfo info, string url)
    {
        // 채널 주소면 '동영상' 탭으로 한 번 더
        if (info.Kind == "playlist" && info.NestedTabs && !_channelRetry && ChannelRe.IsMatch(url))
        {
            _channelRetry = true;
            _urlEdit.Text = Regex.Replace(url, "[?#].*$", "").TrimEnd('/') + "/videos";
            Fetch(forcePlaylist: true);
            return;
        }
        FetchUiIdle();
        if (info.Kind == "playlist" && info.NestedTabs)
        {
            ShowNotice(T("채널 주소예요. 채널의 '동영상' 탭 주소(…/videos)나 재생목록 주소를 넣어 주세요."));
            _statusMsg.Text = T("불러왔어요");
            return;
        }
        if (_setupPending)   // '바로 받기' 끔: 목록에 카드를 만들지 않고 설정 창만 띄운다
        {
            _setupPending = false;
            _autoPending = false;
            _panelOpen = false;
            _urlEdit.Text = "";
            UpdatePanelState();
            _statusMsg.Text = T("불러왔어요");
            var temp = new ReadyItem(info, url, IsSubscribed);
            FreshState(temp);
            if (!temp.CanDownload())
            {
                _toasts.Show("warn", T("받을 수 없는 영상이에요"), info.Title, 5000);
                return;
            }
            await OpenSetupAsync(temp);
            temp.Alive = false;
            if (_sel == temp) SelectReady(_ready.FirstOrDefault(), store: false);
            return;
        }
        var item = AddReady(info, url);
        _statusMsg.Text = T("불러왔어요 - 목록의 [다운로드]를 눌러 받으세요");
        if (_autoPending)   // '바로 받기': 카드를 거치지 않고 바로 받기
        {
            _autoPending = false;
            if (item.CanDownload() && info.Kind == "video")
            {
                if (await DownloadReadyAsync(item))
                {
                    ClosePanel();
                    _toasts.Show("ok", T("다운로드 목록에 추가했어요"), info.Title, 3500);
                    return;
                }
            }
        }
        // 주소 입력 칸은 닫고, 카드는 목록 맨 위에 보여준다
        _panelOpen = false;
        _urlEdit.Text = "";
        UpdatePanelState();
        _qScroll.Offset = new Vector(0, 0);
    }

    private void OnInfoFailed(string message, string log)
    {
        FetchUiIdle();
        _autoPending = false;
        _setupPending = false;
        _lastFetchLog = log;
        ReportError(message, log);
        _statusMsg.Text = T("불러오지 못했어요");
    }

    /// <summary>입력 칸이 열려 있으면 그 안에, 아니면 알림으로 알려준다.</summary>
    private void ReportError(string message, string log = "")
    {
        if (_panelOpen)
        {
            ShowNotice(message, error: true);
            _bFetchLog.IsVisible = log.Trim().Length > 0;
            UpdatePanelState();
        }
        else
        {
            _toasts.Show("error", T("불러오지 못했어요"), message.Length > 160 ? message[..160] : message, 7000);
        }
    }

    private void ShowNotice(string text, bool error = false)
    {
        _vNotice.Classes.Remove("notice");
        _vNotice.Classes.Remove("error");
        _vNotice.Classes.Add(error ? "error" : "notice");
        _vNotice.Text = text;
        _vNotice.IsVisible = text.Length > 0;
        if (text.Length == 0) _bFetchLog.IsVisible = false;
        UpdatePanelState();
    }

    // ---- '받을 영상' 카드 --------------------------------------------------
    private void FreshState(ReadyItem item)
    {
        var info = item.Info;
        var s = _settings;
        (item.SubLangs, item.SubAuto) = Langs.DefaultSelection(info, s.SubDefaultLangs, s.SubDefaultAuto);
        if (info.Kind == "playlist" && s.SubDefaultLangs.Length > 0)
        {
            item.SubLangs = s.SubDefaultLangs.Split(',').Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
            item.SubAuto = s.SubDefaultAuto;
        }
        item.DubLang = info.Kind == "playlist" ? s.DubDefault : "";
        item.TagState = TagState.ForInfo(info, s.AudioTagsDefault, s.EmbedThumbnail, s.AudioTagClean);
        item.VTagState = new TagState(s.EmbedMetadata, s.EmbedThumbnail, null, false);
    }

    private bool IsSubscribed(string url) => _subs.FindUrl(url) != null;

    private ReadyItem AddReady(MediaInfo info, string url)
    {
        var existing = _ready.FirstOrDefault(r => ReferenceEquals(r.Info, info));
        if (existing != null)   // 같은 정보를 다시 올리면 설정만 처음으로
        {
            FreshState(existing);
            SelectReady(existing, store: false);
            return existing;
        }
        var item = new ReadyItem(info, url, IsSubscribed);
        item.DownloadRequested += DownloadReady;
        item.RemoveRequested += RemoveReady;
        item.SelectRequested += it => SelectReady(it);
        item.LoadPlaylistRequested += LoadPlaylistFor;
        item.SubscribeRequested += it => Subscribe(it.SubscribeUrl() ?? it.Url, it.Info.Title);
        FreshState(item);
        _ready.Insert(0, item);
        if (_filter == "history") SetFilter("all");
        _readyPanel.Children.Insert(0, item);
        SelectReady(item);
        ApplyFilter();
        return item;
    }

    private void StoreReadyState()
    {
        var r = _sel;
        if (r == null) return;
        r.SubLangs = _subLangs.ToList();
        r.SubAuto = _subAuto;
        r.DubLang = _dubLang;
        r.TagState = _tagState;
        r.VTagState = _vtagState;
    }

    private void SelectReady(ReadyItem? item, bool store = true)
    {
        if (store) StoreReadyState();
        _sel = item;
        foreach (var r in _ready) r.SetSelected(r == item && _ready.Count > 1);
        if (item != null)
        {
            _info = item.Info;
            _infoUrl = item.Url;
            _subLangs = item.SubLangs.ToList();
            _subAuto = item.SubAuto;
            _dubLang = item.DubLang;
            _tagState = item.TagState;
            _vtagState = item.VTagState;
        }
        else
        {
            _info = null;
            _infoUrl = "";
            _subLangs = new();
            _subAuto = false;
            _dubLang = "";
            _tagState = TagState.ForInfo(null, _settings.AudioTagsDefault, _settings.EmbedThumbnail, _settings.AudioTagClean);
            _vtagState = new TagState(_settings.EmbedMetadata, _settings.EmbedThumbnail, null, false);
        }
        UpdateTagsButton();
        UpdateSubsButton();
        FillQualityCombo();
        UpdateEstimate();
    }

    /// <summary>카드의 [다운로드]: '바로 받기'가 꺼져 있으면 설정 창을 거친다.</summary>
    private void DownloadReady(ReadyItem item)
    {
        if (AutoOn) _ = DownloadReadyAsync(item);
        else _ = OpenSetupAsync(item);
    }

    /// <summary>받기 전 설정 창. [다운로드]를 누르면 고른 값으로 받기 목록에 넣는다.</summary>
    private async Task OpenSetupAsync(ReadyItem item)
    {
        SelectReady(item);
        var s = _settings;
        var subUrl = item.SubscribeUrl();
        var dlg = new DownloadSetupDialog(item.Info, s, _subLangs, _subAuto, _dubLang, _tagState, _vtagState,
            subUrl == null ? null : () => Subscribe(subUrl, item.Info.Title));
        bool ok;
        _setupOpen = true;
        try { ok = await dlg.ShowFor(this); }
        finally { _setupOpen = false; }
        if (!ok) return;
        // 형식·화질·포맷·저장 위치는 다음에도 쓰도록 기억 (위쪽 툴바와 같은 값)
        s.Mode = dlg.Mode;
        s.MaxHeight = dlg.VideoHeight;
        s.Container = dlg.Container;
        s.AudioFormat = dlg.AudioFormat;
        s.AudioQuality = dlg.AudioQuality;
        s.CompatH264 = dlg.CompatH264;
        s.SubMode = dlg.SubMode;
        s.DownloadDir = dlg.Dir;
        s.Save();
        // 자막·더빙·태그는 이 영상에만
        _subLangs = dlg.SubLangs;
        _subAuto = dlg.SubAuto;
        _dubLang = dlg.Dub;
        _tagState = dlg.Tags;
        _vtagState = dlg.VTags;
        StoreReadyState();
        _loadingUi = true;
        _mode.Select(s.Mode);
        FillFormatCombo();
        FillQualityCombo();
        UpdateDestChip();
        UpdateModeEnabled();
        _loadingUi = false;
        if (await DownloadReadyAsync(item))
            _toasts.Show("ok", T("다운로드 목록에 추가했어요"), item.Info.Title, 3500);
    }

    /// <summary>카드의 영상을 받기 목록에 넣는다. 넣었으면 true.</summary>
    private async Task<bool> DownloadReadyAsync(ReadyItem item)
    {
        SelectReady(item);
        int before = _queue.Jobs.Count;
        await AddDownload();
        if (_queue.Jobs.Count <= before) return false;
        RemoveReady(item);
        return true;
    }

    private void RemoveReady(ReadyItem item)
    {
        if (!_ready.Contains(item)) return;
        bool wasSel = item == _sel;
        _ready.Remove(item);
        item.Alive = false;
        _readyPanel.Children.Remove(item);
        if (wasSel)
        {
            _sel = null;
            SelectReady(_ready.FirstOrDefault(), store: false);
        }
        else
        {
            foreach (var r in _ready) r.SetSelected(r == _sel && _ready.Count > 1);
        }
        ApplyFilter();
    }

    private void LoadPlaylistFor(ReadyItem item)
    {
        _urlEdit.Text = item.Url;
        _autoPending = false;
        _setupPending = !AutoOn;
        Fetch(forcePlaylist: true);
    }

    // ==================================================================
    // 다운로드 추가
    // ==================================================================
    private string EnsureDir()
    {
        var d = _settings.DownloadDir;
        if (d.StartsWith('~')) d = Paths.Home() + d[1..];
        try { Directory.CreateDirectory(d); } catch (Exception) { }
        return d;
    }

    private async void ChooseDir()
    {
        var start = await StorageProvider.TryGetFolderFromPathAsync(_settings.DownloadDir);
        var res = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = T("저장 위치 선택"), SuggestedStartLocation = start, AllowMultiple = false,
        });
        var path = res.FirstOrDefault()?.TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return;
        _settings.DownloadDir = path;
        _settings.Save();
        UpdateDestChip();
    }

    private void UpdateDestChip()
    {
        var path = _settings.DownloadDir;
        var name = Path.GetFileName(path.TrimEnd('/', '\\'));
        _destBtn.Text = string.IsNullOrEmpty(name) ? path : name;
        ToolTip.SetTip(_destBtn, path);
    }

    private void DestMenu() => Kit.ShowMenu(_destBtn, new (string?, Action?, bool)[]
    {
        (T("폴더 변경…"), ChooseDir, true),
        (T("폴더 열기"), () => Utils.RevealInExplorer(EnsureDir()), true),
    });

    private async Task<DownloadOptions?> CurrentOptions()
    {
        var s = _settings;
        var ts = CurTags();
        var outDir = EnsureDir();
        if (!Directory.Exists(outDir))
        {
            await MessageBox.Warn(this, T("저장 위치"), T("저장 폴더를 만들 수 없어요:\n{out_dir}", ("out_dir", outDir)));
            return null;
        }
        return new DownloadOptions
        {
            Mode = ModeValue,
            MaxHeight = VideoHeight(),
            Container = s.Container,
            CompatH264 = s.CompatH264,
            AudioFormat = s.AudioFormat,
            AudioQuality = s.AudioQuality,
            SubLangs = string.Join(",", _subLangs),
            AutoSubs = _subAuto,
            DubLang = _dubLang,
            SubMode = s.SubMode,
            Overwrite = s.OverwriteExisting,
            EmbedThumbnail = ts.Cover,
            AudioTags = ts.On,
            TagValues = ts.Values is { Count: > 0 } ? new Dictionary<string, string?>(ts.Values) : null,
            TagSmart = ts.Smart,
            EmbedMetadata = ModeValue == "video" ? ts.On : s.EmbedMetadata,
            OutputDir = outDir,
            FilenameTemplate = s.FilenameTemplate,
            CookiesBrowser = s.CookiesBrowser,
            RateLimit = s.RateLimit,
        };
    }

    private async Task AddDownload()
    {
        var info = _info;
        if (info == null) return;
        if (!_deps.YtDlp.Ok)
        {
            await OpenDepsDialogAsync(T("다운로드하려면 yt-dlp가 필요해요."));
            if (!_deps.YtDlp.Ok) return;
        }
        var missing = _deps.MissingRequired().Where(m => m != "yt-dlp").ToList();
        if (missing.Count > 0)
        {
            if (await MessageBox.Ask(this, T("도구 없음"),
                    T("{join}이(가) 없어서 일부 형식이 실패하거나 화질이 낮을 수 있어요.\n지금 설치할까요?", ("join", string.Join(", ", missing)))))
            {
                await OpenDepsDialogAsync();
                return;
            }
        }
        var opts = await CurrentOptions();
        if (opts == null) return;

        if (info.Kind == "playlist")
        {
            var dlg = new PlaylistDialog(info, _settings.PlaylistFolder, _settings.PlaylistNumbering);
            bool accepted = await dlg.ShowFor(this);
            var chosen = accepted ? dlg.Selected() : new();
            bool makeFolder = dlg.MakeFolder.IsOn(), numbering = dlg.Numbering.IsOn();
            if (chosen.Count == 0) return;
            var folder = makeFolder ? info.Title : "";
            int width = Math.Max(2, info.Entries.Count.ToString().Length);
            foreach (var (idx, entry) in chosen)
            {
                var o = opts.With(x =>
                {
                    x.Subfolder = folder;
                    x.Index = numbering ? idx : null;
                    x.IndexWidth = width;
                });
                _queue.Add(new DownloadJob(entry.Url, entry.Title, o, entry.Thumbnail ?? info.Thumbnail) { Duration = entry.Duration });
            }
            _statusMsg.Text = T("{len}개를 다운로드 목록에 추가했어요", ("len", chosen.Count));
        }
        else
        {
            var url = info.Url.Length > 0 ? info.Url : _infoUrl;
            var dup = _queue.Jobs.FirstOrDefault(j => j.Url == url && j.IsActive && j.Options.Summary() == opts.Summary());
            if (dup != null && !await MessageBox.Ask(this, T("이미 목록에 있어요"), T("같은 설정으로 받는 중이에요. 한 번 더 추가할까요?")))
                return;
            _queue.Add(new DownloadJob(url, info.Title, opts, info.Thumbnail) { Duration = info.Duration });
            _statusMsg.Text = T("다운로드 목록에 추가했어요");
        }
        if (_filter is "history" or "subs" || (_filter != "all" && _filter != opts.Mode)) SetFilter("all");
    }

    private void Redownload(string url)
    {
        if (string.IsNullOrEmpty(url)) return;
        _urlEdit.Text = url;
        _autoPending = false;
        _setupPending = !AutoOn;
        Fetch();
    }
}
