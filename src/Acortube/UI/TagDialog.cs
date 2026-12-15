using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>태그 설정 창 (영상마다). 음원과 영상(MP4 등) 모두.</summary>
public sealed class TagDialog : DialogWindow
{
    private readonly bool _audio;
    private readonly bool _perVideo;
    private readonly bool _hadValues;
    private readonly Dictionary<string, string> _initial = new();
    private readonly CheckBox _on, _cover;
    private readonly CheckBox? _smart;
    private readonly Dictionary<string, TextBox> _edits = new();

    public TagDialog(MediaInfo? info, TagState state, bool audio = true)
        : base(audio ? T("음원 태그") : T("영상 태그"), 500)
    {
        _audio = audio;
        _hadValues = state.Values is { Count: > 0 };
        _perVideo = info is { Kind: "video" };

        _on = Kit.Check(T("태그 넣기"), state.On);
        _on.FontWeight = FontWeight.SemiBold;
        _on.FontSize = 14;
        var desc = Kit.Text(audio
            ? T("음악 앱이나 MP3 플레이어에 보이는 제목·아티스트·앨범·커버예요. 끄면 태그 없이 깨끗한 파일로 저장돼요.")
            : T("MP4·MKV 파일 정보(속성)에 보이는 제목·아티스트·연도·표지예요. 끄면 태그 없이 저장돼요. 건드리지 않으면 유튜브 정보 그대로 들어가요."),
            "muted", wrap: true);

        var body = Kit.Col(8);
        _cover = Kit.Check(audio ? T("앨범 커버 넣기 (영상 썸네일)") : T("표지 이미지 넣기 (영상 썸네일)"), state.Cover);
        body.Children.Add(_cover);
        if (_perVideo)
        {
            var values = state.Values?.ToDictionary(kv => kv.Key, kv => kv.Value ?? "")
                         ?? (audio ? Tags.GuessTags(info!) : Tags.RawTags(info!));
            foreach (var kv in values) _initial[kv.Key] = kv.Value;
            foreach (var f in Tags.Fields)
            {
                var e = new TextBox { Text = values.GetValueOrDefault(f, ""), Watermark = T("비워두면 넣지 않음") };
                _edits[f] = e;
                body.Children.Add(Kit.FormRow(Tags.Label(f), e, 90));
            }
            _edits["year"].MaxLength = 10;
            var bGuess = Kit.Btn(T("자동 정리 값으로"), "ghost",
                T("'아티스트 - 곡명' 을 나누고 (Official Video) 같은 꼬리표를 지운 값"), () => Fill(Tags.GuessTags(info!)));
            var bRaw = Kit.Btn(T("유튜브 원래 값으로"), "ghost", T("영상 제목·채널 이름 그대로"), () => Fill(Tags.RawTags(info!)));
            body.Children.Add(Kit.Row(4, bGuess, bRaw));
        }
        else
        {
            _smart = Kit.Check(T("영상마다 '아티스트 - 곡명'을 나누고 (Official Video) 같은 꼬리표 지우기"), state.Smart);
            body.Children.Add(_smart);
            body.Children.Add(Kit.Text(T("재생목록은 영상마다 값을 미리 볼 수 없어서 자동으로 정리해요."), "small", wrap: true));
        }
        body.Margin = new Thickness(0, 4, 0, 0);
        body.IsEnabled = state.On;
        _on.IsCheckedChanged += (_, _) => body.IsEnabled = _on.IsOn();

        SetBody(Kit.Col(10, _on, desc, body));
        AddOk(T("확인"));
        AddCancel();
    }

    private void Fill(Dictionary<string, string> values)
    {
        foreach (var (f, e) in _edits) e.Text = values.GetValueOrDefault(f, "");
    }

    public TagState Result()
    {
        Dictionary<string, string?>? values = null;
        if (_perVideo)
        {
            values = _edits.ToDictionary(kv => kv.Key, kv => (string?)(kv.Value.Text ?? "").Trim());
            bool same = values.All(kv => _initial.GetValueOrDefault(kv.Key, "") == kv.Value) && values.Count == _initial.Count;
            if (!_audio && same && !_hadValues) values = null;   // 건드리지 않았으면 유튜브 기본값 그대로
        }
        bool smart = !_perVideo && _smart!.IsOn();
        return new TagState(_on.IsOn(), _cover.IsOn(), values, smart);
    }
}
