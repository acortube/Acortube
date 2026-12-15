using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>메인 창: 자막/태그 칩, 목록, 구독, 창 닫기.</summary>
public sealed partial class MainWindow
{
    // ==================================================================
    // 큐 이벤트
    // ==================================================================
    private void OnJobAdded(DownloadJob job)
    {
        var w = new QueueItem(job);
        w.RemoveRequested += j => _queue.Remove(j, _settings.DeletePartialsOnRemove);
        w.RetryRequested += j => { _queue.Retry(j); ScheduleSave(); };
        w.OverwriteRequested += j => { _queue.Retry(j, overwrite: true); ScheduleSave(); };
        job.Changed += UpdateCounts;
        _itemWidgets[job.Id] = w;
        _jobsPanel.Children.Add(w);   // 최근 것이 아래
        ApplyFilter();
        DispatcherTimer.RunOnce(() => _qScroll.ScrollToEnd(), TimeSpan.FromMilliseconds(50));
    }

    private void OnJobRemoved(DownloadJob job)
    {
        job.Changed -= UpdateCounts;
        if (_itemWidgets.Remove(job.Id, out var w))
        {
            w.Detach();
            _jobsPanel.Children.Remove(w);
        }
        ApplyFilter();
    }

    private void OnJobFinished(DownloadJob job)
    {
        if (job.State is JobState.Done or JobState.Failed)
        {
            var summary = job.Options.Summary() + (job.Skipped ? T(" · 이미 있음") : "");
            _history.Add(job.Title, job.Url, job.FilePath, summary, job.State == JobState.Done, job.Error, job.Thumbnail);
            _historyView.Reload();
        }
        if (_closing) return;
        if (job.State == JobState.Done)
        {
            if (job.Skipped) _toasts.Show("warn", T("이미 받은 파일이에요"), job.Title);
            else _toasts.Show("ok", T("다운로드 완료"), job.Title);
        }
        else if (job.State == JobState.Failed)
        {
            var text = job.Error ?? job.Title;
            _toasts.Show("error", T("다운로드 실패"), text.Length > 140 ? text[..140] : text, 8000);
        }
    }

    // ==================================================================
    // 구독 (자동 백업)
    // ==================================================================
    /// <summary>구독에 저장할 받기 설정: 지금 툴바 설정에서 영상마다 다른 값(태그 직접 입력·구간 등)은 뺀다.</summary>
    private async Task<DownloadOptions?> SubscriptionOptions()
    {
        var opts = await CurrentOptions();
        if (opts == null) return null;
        var s = _settings;
        bool tagsOn = opts.Mode == "audio" ? opts.AudioTags : opts.EmbedMetadata;
        return opts.With(o =>
        {
            o.OutputDir = "";
            o.Subfolder = "";
            o.Index = null;
            o.Overwrite = false;
            o.TagValues = null;
            o.TagSmart = tagsOn && s.AudioTagClean;
            o.SubLangs = s.SubDefaultLangs;
            o.AutoSubs = s.SubDefaultAuto;
            o.DubLang = s.DubDefault;
            o.SectionStart = null;
            o.SectionEnd = null;
        });
    }

    private async void Subscribe(string url, string title = "")
    {
        var (kind, norm) = SubCore.ClassifyUrl(url);
        if (kind == null)
        {
            await MessageBox.Info(this, T("구독할 수 없는 주소"), T("유튜브 채널(@이름) 또는 재생목록(list=) 주소만 구독할 수 있어요."));
            return;
        }
        var existing = _subs.FindUrl(norm);
        if (existing != null)
        {
            SetFilter("subs");
            _toasts.Show("warn", T("이미 구독 중이에요"), existing.DisplayTitle());
            return;
        }
        var opts = await SubscriptionOptions();
        if (opts == null) return;
        var dlg = new SubscribeDialog(norm, kind, title, opts.Summary(), EnsureDir());
        if (!await dlg.ShowFor(this)) return;
        var sub = new Subscription
        {
            Url = norm,
            Kind = kind,
            Title = title,
            Folder = (dlg.Folder.Text ?? "").Trim(),
            Options = opts.ToJson(),
            Initial = dlg.Initial(),
            SkipShorts = dlg.SkipShorts.IsOn(),
            SkipLive = dlg.SkipLive.IsOn(),
        };
        _subs.Add(sub);
        SetFilter("subs");
        _subsView.Reload();
        foreach (var r in _ready) r.UpdateSubscribed(IsSubscribed);
        _toasts.Show("ok", T("구독했어요"), sub.DisplayTitle());
        if (_depsReady) _subChecker.Check(new[] { sub });   // 바로 한 번 확인 (처음 설정에 따라 받거나 기록만)
    }

    private async void ResetSubOptions(string id)
    {
        var sub = _subs.Get(id);
        var opts = await SubscriptionOptions();
        if (sub == null || opts == null) return;
        sub.Options = opts.ToJson();
        _subs.Save();
        _subsView.Reload();
        _toasts.Show("ok", T("받을 설정을 바꿨어요"), opts.Summary());
    }

    /// <summary>구독에서 새 영상을 찾으면 다운로드 목록에 넣는다.</summary>
    private void OnSubFound(Subscription sub, List<FoundEntry> entries)
    {
        DownloadOptions baseOpts;
        try { baseOpts = DownloadOptions.FromJson(sub.Options); }
        catch (Exception) { baseOpts = new DownloadOptions(); }
        var s = _settings;
        var opts = baseOpts.With(o =>
        {
            o.OutputDir = EnsureDir();
            o.Subfolder = sub.Folder.Length > 0 ? sub.Folder : sub.Title;
            o.Index = null;
            o.CookiesBrowser = s.CookiesBrowser;
            o.RateLimit = s.RateLimit;
        });
        var active = _queue.Jobs.Where(j => j.IsActive).Select(j => j.Url).ToHashSet();
        int added = 0;
        foreach (var e in entries)
        {
            if (active.Contains(e.Url)) continue;
            _queue.Add(new DownloadJob(e.Url, e.Title, opts, e.Thumbnail) { Duration = e.Duration });
            added++;
        }
        if (added == 0) return;
        var title = T("구독: {title}", ("title", sub.DisplayTitle()));
        var body = T("새 영상 {n}개를 받아요", ("n", added));
        if (IsVisible && WindowState != WindowState.Minimized) _toasts.Show("ok", title, body);
        else if (HasTray) DesktopNotifier.Show(title, body, RaiseWindow);
    }

    /// <summary>자동 확인 때가 됐으면 켜진 구독을 모두 확인한다.</summary>
    private void MaybeCheckSubs()
    {
        var s = _settings;
        if (!s.SubsAutoCheck || !_depsReady || _subChecker.Busy) return;
        if (!_subs.Items.Any(x => x.Enabled)) return;
        var interval = TimeSpan.FromHours(Math.Clamp(s.SubsIntervalHours, 1, 24));
        var last = Utils.ParseIso(s.SubsLastCheck);
        if (last != null && DateTime.Now - last.Value < interval) return;
        s.SubsLastCheck = Utils.NowIso();
        s.Save();
        _subChecker.CheckEnabled();
    }

    /// <summary>트레이 메뉴: 켜진 구독을 지금 확인.</summary>
    public void CheckSubsNow() => _subChecker.CheckEnabled();

    /// <summary>트레이 메뉴: 완전히 끝내기.</summary>
    public void QuitFromTray()
    {
        _quitRequested = true;
        RaiseWindow();
        Close();
    }

    // ---- 필터 / 목록 관리 --------------------------------------------------
    private void SetFilterButtons(string key)
    {
        foreach (var (k, b) in _filterBtns)
            if (k == key) b.Classes.Add("selected"); else b.Classes.Remove("selected");
    }

    private void SetFilter(string key)
    {
        _filter = key;
        SetFilterButtons(key);
        bool hist = key == "history", subs = key == "subs";
        _historyView.IsVisible = hist;
        _subsView.IsVisible = subs;
        _qScroll.IsVisible = !hist && !subs;
        _bListMenu.IsVisible = !hist && !subs;
        _qStatus.IsVisible = !hist && !subs;
        if (subs) _subsView.Reload();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        if (_jobsPanel == null) return;
        int shown = 0;
        foreach (var w in _itemWidgets.Values)
        {
            bool ok = _filter is "all" or "history" or "subs" || w.Job.Options.Mode == _filter;
            w.IsVisible = ok;
            if (ok) shown++;
        }
        shown += _ready.Count;
        _qEmpty.IsVisible = shown == 0;
        if (_itemWidgets.Count > 0 && shown == 0)
        {
            _qEmptyTitle.Text = _filter == "video" ? T("받은 동영상이 없어요") : T("받은 오디오가 없어요");
            _qEmptySub.Text = T("다른 탭에서 전체 목록을 볼 수 있어요.");
        }
        else
        {
            _qEmptyTitle.Text = T("링크를 붙여넣어 시작하세요");
            _qEmptySub.Text = T("위의 [링크 붙여넣기]를 누르거나, 창에 주소를 끌어다 놓아도 돼요.\n유튜브 영상·재생목록·쇼츠 주소를 지원해요.");
        }
    }

    private void ListMenu() => Kit.ShowMenu(_bListMenu, new (string?, Action?, bool)[]
    {
        (T("완료 항목 정리"), () => _queue.ClearFinished(_settings.DeletePartialsOnRemove), true),
        (T("모두 취소"), _queue.CancelAll, true),
    }, PlacementMode.BottomEdgeAlignedRight);

    private void UpdateCounts()
    {
        var c = _queue.Counts();
        int running = c.GetValueOrDefault(JobState.Running), queued = c.GetValueOrDefault(JobState.Queued);
        int done = c.GetValueOrDefault(JobState.Done), failed = c.GetValueOrDefault(JobState.Failed);
        int canceled = c.GetValueOrDefault(JobState.Canceled);
        int active = running + queued;
        var parts = new List<string> { T("{len} 아이템", ("len", _queue.Jobs.Count)) };
        if (running > 0) parts.Add(T("진행 {v}", ("v", running)));
        if (queued > 0) parts.Add(T("대기 {v}", ("v", queued)));
        if (done > 0) parts.Add(T("완료 {v}", ("v", done)));
        if (failed > 0) parts.Add(T("실패 {v}", ("v", failed)));
        if (canceled > 0) parts.Add(T("취소 {v}", ("v", canceled)));
        _qStatus.Text = string.Join(" · ", parts);
        var title = AppInfo.Name;
        if (running > 0)
        {
            var fr = _queue.Jobs.Where(j => j.State == JobState.Running && j.Fraction != null).Select(j => j.Fraction!.Value).ToList();
            title = fr.Count > 0
                ? T("{int}% · {active}개 진행 - {APP_NAME}", ("int", (int)(fr.Average() * 100)), ("active", active), ("APP_NAME", AppInfo.Name))
                : T("{active}개 진행 - {APP_NAME}", ("active", active), ("APP_NAME", AppInfo.Name));
        }
        if (Title != title) Title = title;
    }

    private void OnAllDone(int ok, int fail)
    {
        var msg = T("다운로드가 끝났어요 · 성공 {ok}개", ("ok", ok)) + (fail > 0 ? T(", 실패 {fail}개", ("fail", fail)) : "");
        _statusMsg.Text = msg;
        if (!_settings.NotifyOnFinish) return;
        if (!IsActive) FlashTaskbar();
        if (HasTray && !IsActive) DesktopNotifier.Show(AppInfo.Name, msg, RaiseWindow);
    }

    // ==================================================================
    // 자막 / 태그
    // ==================================================================
    private async void ChooseSubs()
    {
        bool audio = ModeValue == "audio";
        var dlg = new SubtitleDialog(_info, _subLangs, _subAuto, _settings.SubMode, audio, _dubLang);
        if (!await dlg.ShowFor(this)) return;
        var (langs, auto, mode) = dlg.ResultSelection();
        _subLangs = langs;
        _subAuto = auto;
        _dubLang = dlg.ResultDub();
        if (!audio)
        {
            _settings.SubMode = mode;
            _settings.Save();
        }
        UpdateSubsButton();
        StoreReadyState();
    }

    private TagState CurTags() => ModeValue == "audio" ? _tagState : _vtagState;

    private async void ChooseTags()
    {
        bool audio = ModeValue == "audio";
        var dlg = new TagDialog(_info, CurTags(), audio);
        if (!await dlg.ShowFor(this)) return;
        var result = dlg.Result();
        if (audio) _tagState = result; else _vtagState = result;
        StoreReadyState();
        UpdateTagsButton();
    }

    private void UpdateTagsButton()
    {
        var ts = CurTags();
        var text = ts.ButtonText();
        var prefix = T("태그: ");
        if (text.StartsWith(prefix)) text = text[prefix.Length..];
        _bTags.Text = text;
        if (ts.On && ts.Values is { Count: > 0 } v)
        {
            ToolTip.SetTip(_bTags, string.Join("\n", new[] { ("title", T("제목")), ("artist", T("아티스트")), ("album", T("앨범")), ("year", T("연도")) }
                .Select(p => $"{p.Item2}: {v.GetValueOrDefault(p.Item1) ?? ""}")));
        }
        else ToolTip.SetTip(_bTags, T("음원 파일의 제목·아티스트·앨범·커버 태그를 넣을지, 어떤 값으로 넣을지 골라요"));
    }

    private void UpdateSubsButton()
    {
        bool audio = ModeValue == "audio";
        var full = Langs.Summarize(_subLangs, _subAuto, _settings.SubMode, audio, _dubLang);
        var names = _subLangs.Select(c => Langs.BaseName(c)).ToList();
        var text = names.Count > 0
            ? string.Join(", ", names.Take(2)) + (names.Count > 2 ? T(" 외 {v}", ("v", names.Count - 2)) : "")
            : T("없음");
        var info = _info;
        if (names.Count == 0 && info is { Kind: "video" } && info.Subtitles.Count == 0 && info.AutoCaptions.Count == 0)
            text = T("자막 없음");
        if (_dubLang.Length > 0) text += T(" · {dub_name} 더빙", ("dub_name", Langs.DubName(_dubLang)));
        ToolTip.SetTip(_bSubs, T("받을 자막 언어, 더빙(음성 언어), 저장 방식을 골라요 (영상마다 따로 정할 수 있어요)\n지금: ") + full);
        _bSubs.Text = text;
    }

    // ---- 목록 저장 --------------------------------------------------------
    private void ScheduleSave()
    {
        if (!_closing && !_saveTimer.IsEnabled) _saveTimer.Start();
    }

    private void SaveQueue()
    {
        if (!_closing) QueueStore.Save(_queue.Jobs);
    }

    private void RestoreQueue()
    {
        var jobs = QueueStore.Load();
        if (jobs.Count == 0) return;
        foreach (var job in jobs) _queue.Add(job);
        int waiting = jobs.Count(j => j.State == JobState.Queued);
        if (waiting > 0) _statusMsg.Text = T("지난번에 받던 {waiting}개를 이어서 받아요", ("waiting", waiting));
    }

    // ==================================================================
    // 클립보드 / 끌어다 놓기 / 종료
    // ==================================================================
    private async void MaybePasteClipboard()
    {
        if (!_settings.ClipboardAutofetch || _fetcher.Busy || !_deps.YtDlp.Ok) return;
        if ((_urlEdit.Text ?? "").Trim().Length > 0) return;
        var text = await ClipboardText();
        if (text.Length > 0 && text != _lastClip && Utils.IsYoutubeUrl(text))
        {
            _lastClip = text;
            _urlEdit.Text = text;
            Fetch();
        }
    }

    private static string DroppedUrl(DragEventArgs e)
    {
#pragma warning disable CS0618   // 11.x 의 IDataObject API
        var url = "";
        if (e.Data.Contains(DataFormats.Files))
        {
            var f = e.Data.GetFiles()?.FirstOrDefault();
            if (f != null && !f.Path.IsFile) url = f.Path.ToString();
        }
        if (url.Length == 0)
        {
            var text = (e.Data.GetText() ?? "").Trim();
            if (text.Length > 0) url = text.Split('\n')[0].Trim();
        }
#pragma warning restore CS0618
        return url;
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = Utils.IsUrl(DroppedUrl(e)) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var url = DroppedUrl(e);
        if (!Utils.IsUrl(url)) return;
        _urlEdit.Text = url;
        _autoPending = _autoToggle.IsChecked == true;
        Fetch();
        e.DragEffects = DragDropEffects.Copy;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_closeConfirmed)
        {
            base.OnClosing(e);
            return;
        }
        e.Cancel = true;
        // '창을 닫아도 트레이에서 계속 실행': 창만 숨기고 구독 확인·다운로드는 계속
        if (_settings.CloseToTray && HasTray && !_quitRequested)
        {
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                DesktopNotifier.Show(AppInfo.Name, T("트레이에서 계속 실행돼요. 완전히 끄려면 아이콘을 오른쪽 클릭 → [종료]."), RaiseWindow);
            }
            return;
        }
        Dispatcher.UIThread.Post(ConfirmQuit);
    }

    private async void ConfirmQuit()
    {
        if (_queue.HasActive())
        {
            bool quit = await MessageBox.Ask(this, T("종료"),
                T("받는 중이거나 대기 중인 다운로드가 있어요.\n지금 종료하면 다음에 켤 때 이어서 받아요."), T("종료"), T("계속 받기"));
            if (!quit)
            {
                _quitRequested = false;
                return;
            }
        }
        // 지금 상태(진행 중 → 대기)로 목록을 저장한 다음 취소
        SaveQueue();
        _closing = true;
        _saveTimer.Stop();
        _queue.CancelAll();
        _fetcher.Abort();
        _subChecker.Stop();
        _subTimer.Stop();
        _settings.Save();
        _closeConfirmed = true;
        Close();
        ShutdownApp?.Invoke();
    }

    private void FlashTaskbar()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var h = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (h != IntPtr.Zero) NativeFlash.Flash(h);
        }
        catch (Exception) { }
    }
}

/// <summary>작업 표시줄 깜빡이기 (Windows).</summary>
internal static class NativeFlash
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    public static void Flash(IntPtr hwnd)
    {
        var fi = new FLASHWINFO
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<FLASHWINFO>(),
            hwnd = hwnd, dwFlags = 3 | 12, uCount = 3, dwTimeout = 0,   // FLASHW_ALL | FLASHW_TIMERNOFG
        };
        FlashWindowEx(ref fi);
    }
}
