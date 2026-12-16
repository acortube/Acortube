using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>설정 창.</summary>
public sealed class SettingsDialog : DialogWindow
{
    private readonly Settings _s;
    private readonly ComboBox _lang, _theme, _nameCombo, _cookies;
    private readonly TextBox _dir, _nameEdit, _rate, _subDefault;
    private readonly Stepper _concurrent, _subsInterval;
    private readonly CheckBox _meta, _audioTags, _audioClean, _compat, _overwrite, _delPartials, _subDefaultAuto,
        _plFolder, _plNumber, _plPrefer, _subsAuto, _closeTray, _autoUpdate, _clipboard, _notify;
    private readonly List<string> _langCodes = new() { Auto };
    private readonly List<string> _presetValues = new();
    private readonly List<string> _cookieKeys = new();

    public SettingsDialog(Settings settings) : base(T("설정"), 680, 740)
    {
        _s = settings;
        var body = Kit.Col(12);
        body.Margin = new Thickness(0, 0, 14, 0);

        // 언어
        var langNames = new List<string> { T("자동 (시스템 언어)") };
        foreach (var (code, name) in Languages) { langNames.Add(name); _langCodes.Add(code); }
        _lang = new ComboBox { ItemsSource = langNames, SelectedIndex = Math.Max(0, _langCodes.IndexOf(settings.Language)), MinWidth = 220 };
        body.Children.Add(Kit.Group(T("언어 / Language"), Kit.FormRow(T("표시 언어"), _lang),
            Kit.Hint(T("언어는 프로그램을 다시 시작하면 바뀌어요."), 150)));

        // 화면 (테마)
        _theme = new ComboBox
        {
            ItemsSource = new[] { T("어두운 테마"), T("밝은 테마"), T("시스템 설정 따라가기") },
            SelectedIndex = Math.Max(0, Array.IndexOf(Settings.Themes, settings.Theme)), MinWidth = 220,
        };
        _theme.SelectionChanged += (_, _) => App.ApplyTheme(Settings.Themes[Math.Max(0, _theme.SelectedIndex)]);   // 고르면 바로 미리 보기
        Closed += (_, _) => App.ApplyTheme(_s.Theme);   // [취소]면 원래 테마로 (저장했으면 새 테마 그대로)
        body.Children.Add(Kit.Group(T("화면"), Kit.FormRow(T("테마"), _theme)));

        // 저장
        _dir = new TextBox { Text = settings.DownloadDir };
        var browse = Kit.Btn(T("찾아보기"), click: Browse);
        var dirRow = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        browse.Margin = new Thickness(8, 0, 0, 0);
        dirRow.Children.Add(browse);
        dirRow.Children.Add(_dir);
        var presetLabels = new List<string>();
        foreach (var (label, tpl) in Settings.FilenamePresets) { presetLabels.Add(label); _presetValues.Add(tpl); }
        presetLabels.Add(T("직접 입력"));
        _presetValues.Add("");
        int idx = _presetValues.IndexOf(settings.FilenameTemplate);
        if (idx < 0 || idx == _presetValues.Count - 1) idx = _presetValues.Count - 1;
        _nameCombo = new ComboBox { ItemsSource = presetLabels, SelectedIndex = idx, MinWidth = 220 };
        _nameEdit = new TextBox { Text = settings.FilenameTemplate, Watermark = "%(title)s [%(id)s].%(ext)s" };
        var nameEditRow = Kit.FormRow("", _nameEdit);
        nameEditRow.IsVisible = idx == _presetValues.Count - 1;
        _nameCombo.SelectionChanged += (_, _) =>
        {
            var data = _presetValues[Math.Max(0, _nameCombo.SelectedIndex)];
            nameEditRow.IsVisible = data.Length == 0;
            if (data.Length > 0) _nameEdit.Text = data;
        };
        body.Children.Add(Kit.Group(T("저장"),
            Kit.FormRow(T("기본 저장 위치"), dirRow),
            Kit.FormRow(T("파일 이름 규칙"), _nameCombo),
            nameEditRow,
            Kit.Hint(T("yt-dlp 출력 템플릿 문법을 그대로 써요. 예: %(uploader)s/%(title)s.%(ext)s"), 150)));

        // 다운로드
        _concurrent = new Stepper(1, 5, settings.MaxConcurrent, T("동시 다운로드 수"));
        _rate = new TextBox { Text = settings.RateLimit, Watermark = T("비워두면 제한 없음 (예: 5M, 800K)") };
        _meta = Kit.Check(T("영상 파일에 제목·채널 등 메타데이터 넣기"), settings.EmbedMetadata);
        _audioTags = Kit.Check(T("음원에 태그 넣기"), settings.AudioTagsDefault);
        _audioClean = Kit.Check(T("음원 태그 자동 정리"), settings.AudioTagClean);
        _compat = Kit.Check(T("편집 호환 (H.264) 우선"), settings.CompatH264);
        _overwrite = Kit.Check(T("같은 이름의 파일이 있으면 덮어쓰기"), settings.OverwriteExisting);
        _delPartials = Kit.Check(T("목록에서 지울 때 받다 만 파일(.part 등)도 함께 삭제"), settings.DeletePartialsOnRemove);
        body.Children.Add(Kit.Group(T("다운로드"),
            Kit.FormRow(T("동시 다운로드 수"), _concurrent),
            Kit.FormRow(T("속도 제한"), _rate),
            _meta, _audioTags, Kit.Hint(T("기본값이에요. 영상마다 [태그] 버튼으로 바꿀 수 있어요.")),
            _audioClean, Kit.Hint(T("'아티스트 - 곡명'을 나누고, (Official Video) 같은 꼬리표를 지워요.")),
            _compat, Kit.Hint(T("CapCut·프리미어 같은 편집 프로그램에서 잘 열려요. 화질이 최대 1080p로 제한될 수 있어요.")),
            _overwrite, Kit.Hint(T("끄면 건너뛰고 목록에 '이미 받은 파일'로 표시해요.")),
            _delPartials));

        // 자막
        _subDefault = new TextBox { Text = settings.SubDefaultLangs, Watermark = T("비워두면 미리 고르지 않음 (예: ko,en)") };
        _subDefaultAuto = Kit.Check(T("올린 자막이 없으면 자동 생성 자막으로 골라두기"), settings.SubDefaultAuto);
        body.Children.Add(Kit.Group(T("자막 기본값 (자막은 영상마다 [자막] 버튼으로 골라요)"),
            Kit.FormRow(T("미리 골라둘 언어"), _subDefault), _subDefaultAuto));

        // 재생목록
        _plFolder = Kit.Check(T("재생목록 이름으로 폴더 만들기"), settings.PlaylistFolder);
        _plNumber = Kit.Check(T("파일 이름 앞에 재생목록 번호 붙이기"), settings.PlaylistNumbering);
        _plPrefer = Kit.Check(T("재생목록이 붙은 영상 주소는 목록 전체 불러오기"), settings.PreferPlaylist);
        body.Children.Add(Kit.Group(T("재생목록"), _plFolder, _plNumber, _plPrefer,
            Kit.Hint(T("영상 주소에 재생목록(list=)이 붙어 있을 때 영상 하나 대신 재생목록 전체를 보여줘요."))));

        // 구독 (자동 백업)
        _subsAuto = Kit.Check(T("구독한 채널·재생목록의 새 영상을 자동으로 확인"), settings.SubsAutoCheck);
        _subsInterval = new Stepper(1, 24, settings.SubsIntervalHours, T("확인 간격"));
        var intervalRow = Kit.Row(8, _subsInterval, Kit.Text(T(" 시간마다").Trim(), "muted"));
        _closeTray = Kit.Check(T("창을 닫아도 트레이에서 계속 실행"), settings.CloseToTray);
        body.Children.Add(Kit.Group(T("구독 (자동 백업)"), _subsAuto, Kit.FormRow(T("확인 간격"), intervalRow), _closeTray,
            Kit.Hint(T("켜 두면 창을 닫아도 구독 확인과 다운로드가 계속돼요. 완전히 끄려면 트레이 아이콘을 오른쪽 클릭 → [종료]를 누르세요."))));

        // 로그인 쿠키
        var cookieLabels = new List<string>();
        foreach (var (key, label) in Settings.CookieBrowsers) { cookieLabels.Add(label); _cookieKeys.Add(key); }
        _cookies = new ComboBox { ItemsSource = cookieLabels, SelectedIndex = Math.Max(0, _cookieKeys.IndexOf(settings.CookiesBrowser)), MinWidth = 220 };
        body.Children.Add(Kit.Group(T("브라우저 쿠키 (연령 제한·멤버십·봇 확인 영상용)"),
            Kit.FormRow(T("쿠키 가져올 브라우저"), _cookies),
            Kit.Hint(T("평소에는 '사용 안 함'을 권장해요. 봇 확인이 뜨면 먼저 VPN(Cloudflare WARP 등)을 꺼 보세요. 쿠키가 꼭 필요하면 유튜브에 로그인된 Firefox를 고르세요. Windows의 최신 크롬·엣지·웨일은 쿠키를 암호화해서 읽을 수 없는 경우가 많아요."), 0)));

        // 브라우저 연동 (확장 프로그램 + acortube:// 링크)
        body.Children.Add(BrowserGroup());

        // 기타
        _autoUpdate = Kit.Check(T("시작할 때 yt-dlp 자동 업데이트"), settings.AutoUpdateYtdlp);
        _clipboard = Kit.Check(T("창을 열 때 복사된 유튜브 주소 자동으로 불러오기"), settings.ClipboardAutofetch);
        _notify = Kit.Check(T("다운로드가 모두 끝나면 알림"), settings.NotifyOnFinish);
        body.Children.Add(Kit.Group(T("기타"),
            _autoUpdate, Kit.Hint(T("유튜브가 바뀌어도 계속 받을 수 있게, 하루에 한 번만 확인해요.")),
            _clipboard, Kit.Hint(T("끄는 것을 권장해요. 직접 [링크 붙여넣기]를 눌러 불러오는 쪽이 안전해요.")),
            _notify));

        SetBody(new ScrollViewer { Content = body });
        AddOk(T("저장"), Save);
        AddCancel();
    }

    private Control BrowserGroup()
    {
        var extDir = DeepLink.ExtensionDir();
        var children = new List<Control>
        {
            Kit.Text(T("크롬·엣지·웨일에 Acortube 확장 프로그램을 넣으면, 유튜브 영상 페이지의 [Acortube] 버튼이나 오른쪽 클릭 → [Acortube로 보내기]로 바로 받을 수 있어요. '바로 받기'가 꺼져 있으면 설정 창이 먼저 떠요."), "small", wrap: true),
            Kit.Text(T("넣는 방법: 브라우저 주소창에 chrome://extensions (엣지는 edge://extensions, 웨일은 whale://extensions) → [개발자 모드] 켜기 → [압축해제된 확장 프로그램을 로드합니다] → 아래 [확장 프로그램 폴더 열기]로 열린 폴더를 고르세요."), "small", wrap: true),
        };
        var openBtn = Kit.Btn(T("확장 프로그램 폴더 열기"), "ghost", extDir, () =>
        {
            if (extDir != null) Utils.RevealInExplorer(extDir);
        });
        openBtn.IsEnabled = extDir != null;
        var row = Kit.Row(8, openBtn);
        if (OperatingSystem.IsWindows())
        {
            var status = Kit.Text("", "small", wrap: true);
            void Refresh()
            {
                var exe = DeepLink.RegisteredExe();
                status.Text = exe != null && File.Exists(exe)
                    ? T("acortube:// 링크를 여는 프로그램: ") + exe
                    : T("acortube:// 링크가 아직 연결되지 않았어요. [이 프로그램으로 연결]을 눌러 주세요.");   // 보통은 켤 때 자동으로 연결된다
            }
            var linkBtn = Kit.Btn(T("이 프로그램으로 연결"), "ghost", T("브라우저에서 보낸 영상을 지금 실행 중인 이 Acortube가 받게 해요."), () =>
            {
                if (OperatingSystem.IsWindows() && Environment.ProcessPath is { } exe) DeepLink.EnsureRegistered(exe, force: true);
                Refresh();
            });
            row.Children.Add(linkBtn);
            Refresh();
            children.Add(row);
            children.Add(status);
        }
        else
        {
            children.Add(row);
        }
        if (extDir == null)
            children.Add(Kit.Text(T("확장 프로그램 폴더를 찾지 못했어요. 프로그램을 다시 설치해 주세요."), "error", wrap: true));
        return Kit.Group(T("브라우저 연동"), children.ToArray());
    }

    private async void Browse()
    {
        var start = await StorageProvider.TryGetFolderFromPathAsync(_dir.Text ?? "");
        var res = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = T("저장 위치 선택"), SuggestedStartLocation = start, AllowMultiple = false,
        });
        var path = res.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) _dir.Text = path;
    }

    private bool Save()
    {
        var s = _s;
        s.Language = _langCodes[Math.Max(0, _lang.SelectedIndex)];
        s.Theme = Settings.Themes[Math.Max(0, _theme.SelectedIndex)];
        var dir = (_dir.Text ?? "").Trim();
        if (dir.Length > 0) s.DownloadDir = dir;
        var tpl = (_nameEdit.Text ?? "").Trim();
        if (!tpl.Contains("%(ext)s")) tpl = (tpl.Length > 0 ? tpl : "%(title)s [%(id)s]") + ".%(ext)s";
        s.FilenameTemplate = tpl;
        s.MaxConcurrent = _concurrent.Value;
        s.RateLimit = (_rate.Text ?? "").Trim();
        s.EmbedMetadata = _meta.IsOn();
        s.AudioTagsDefault = _audioTags.IsOn();
        s.AudioTagClean = _audioClean.IsOn();
        s.SubDefaultLangs = (_subDefault.Text ?? "").Trim().Replace(" ", "");
        s.SubDefaultAuto = _subDefaultAuto.IsOn();
        s.OverwriteExisting = _overwrite.IsOn();
        s.CompatH264 = _compat.IsOn();
        s.DeletePartialsOnRemove = _delPartials.IsOn();
        s.PlaylistFolder = _plFolder.IsOn();
        s.PlaylistNumbering = _plNumber.IsOn();
        s.PreferPlaylist = _plPrefer.IsOn();
        s.CookiesBrowser = _cookieKeys[Math.Max(0, _cookies.SelectedIndex)];
        s.AutoUpdateYtdlp = _autoUpdate.IsOn();
        s.ClipboardAutofetch = _clipboard.IsOn();
        s.NotifyOnFinish = _notify.IsOn();
        s.SubsAutoCheck = _subsAuto.IsOn();
        s.SubsIntervalHours = _subsInterval.Value;
        s.CloseToTray = _closeTray.IsOn();
        s.Save();
        return true;
    }
}
