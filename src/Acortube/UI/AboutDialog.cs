using System.Runtime.InteropServices;
using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>앱 정보 창: 버전, 사용 중인 도구 버전, 데이터 폴더, 안내문. (문제 신고용 정보 복사 포함)</summary>
public sealed class AboutDialog : DialogWindow
{
    public static string Notice => T("Acortube는 yt-dlp와 FFmpeg를 이용하는 화면(GUI) 프로그램이에요. MIT 라이선스로 공개돼 있어요.");
    public static string Licenses => T("사용한 도구: yt-dlp(Unlicense), FFmpeg(LGPL/GPL), .NET(MIT), Avalonia(MIT). 각 도구는 자기 라이선스를 따라요.");

    public static string ToolLine(Tool? tool)
    {
        if (tool is not { Ok: true }) return T("없음");
        return (tool.Version ?? T("설치됨")) + (tool.Managed ? T(" · Acortube 폴더") : T(" · 시스템"));
    }

    public static string Runtime() =>
        $".NET {Environment.Version} · Avalonia {typeof(Avalonia.Application).Assembly.GetName().Version?.ToString(3)}";

    /// <summary>문제를 알릴 때 붙여넣기 좋은 한 덩어리 정보.</summary>
    public static string ReportText(Deps? deps)
    {
        var d = deps ?? new Deps();
        var js = d.Js;
        return string.Join("\n", new[]
        {
            $"{AppInfo.Name} {AppInfo.VersionText()}",
            $"yt-dlp: {ToolLine(d.YtDlp)}",
            $"ffmpeg: {ToolLine(d.Ffmpeg)}",
            T("JS 런타임: {v}", ("v", js != null ? js.Name + " " + ToolLine(js) : T("없음"))),
            Runtime(),
            $"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})",
            AppInfo.RepoUrl,
        });
    }

    public AboutDialog(Deps? deps) : base(T("{APP_NAME} 정보", ("APP_NAME", AppInfo.Name)), 540)
    {
        var icon = new Image { Source = Kit.AppIconBitmap(), Width = 72, Height = 72, VerticalAlignment = VerticalAlignment.Top };
        var title = Kit.Text(AppInfo.Name, "bigTitle");
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
        head.Children.Add(icon);
        var col = Kit.Col(2, title, Kit.Text(T("버전 {version_text}", ("version_text", AppInfo.VersionText()))),
            Kit.Text(T("yt-dlp 기반 유튜브 다운로더"), "muted"));
        Grid.SetColumn(col, 1);
        head.Children.Add(col);

        var d = deps ?? new Deps();
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 18, RowSpacing = 7 };
        int r = 0;
        void Row(string name, Control value)
        {
            form.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var k = Kit.Text(name, "muted");
            Grid.SetRow(k, r);
            Grid.SetRow(value, r);
            Grid.SetColumn(value, 1);
            form.Children.Add(k);
            form.Children.Add(value);
            r++;
        }
        SelectableTextBlock Val(string v) => new() { Text = v, TextWrapping = TextWrapping.Wrap };
        Row("yt-dlp", Val(ToolLine(d.YtDlp)));
        Row("ffmpeg", Val(ToolLine(d.Ffmpeg)));
        Row(T("JS 런타임"), Val(d.Js != null ? $"{d.Js.Name} {ToolLine(d.Js)}" : T("없음")));
        Row(T("실행 환경"), Val(Runtime()));
        var dataPath = Paths.DataDir();
        Row(T("데이터 폴더"), Val(dataPath));
        var repo = Kit.Btn(AppInfo.RepoUrl.Replace("https://", ""), "link", AppInfo.RepoUrl, () => Utils.OpenWithShell(AppInfo.RepoUrl));
        repo.HorizontalAlignment = HorizontalAlignment.Left;
        Row(T("저장소"), repo);

        var divider = new Border();
        divider.Classes.Add("divider");
        SetBody(Kit.Col(12, head, divider, form, Kit.Text(Notice, "muted", wrap: true), Kit.Text(Licenses, "small", wrap: true)));

        var copy = Kit.Btn(T("정보 복사"), "ghost", T("문제를 알릴 때 붙여넣을 수 있게 버전 정보를 복사해요"));
        copy.Click += async (_, _) =>
        {
            await Kit.CopyText(this, ReportText(deps));
            copy.Content = T("복사했어요 ✓");
        };
        LeftButtons.Children.Add(copy);
        LeftButtons.Children.Add(Kit.Btn(T("데이터 폴더 열기"), "ghost", click: () => Utils.RevealInExplorer(dataPath)));
        LeftButtons.Children.Add(Kit.Btn(T("GitHub 저장소"), "ghost", AppInfo.RepoUrl, () => Utils.OpenWithShell(AppInfo.RepoUrl)));
        AddOk(T("닫기"));
    }
}
