using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Acortube.UI;

/// <summary>간단한 표 (머리줄 + 가상화된 줄 목록). 기록·구독 탭에서 사용.</summary>
public sealed class TableView<T> : DockPanel where T : class
{
    private readonly ListBox _list;
    private readonly string _columns;

    public event Action<T>? RowDoubleClicked;
    /// <summary>오른쪽 클릭: (줄, 기준 컨트롤)</summary>
    public event Action<T, Control>? RowContextRequested;

    public TableView(string columns, string[] headers, Func<T, Control[]> cells)
    {
        _columns = columns;
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 12 };
        for (int i = 0; i < headers.Length; i++)
        {
            var t = new TextBlock { Text = headers[i] };
            Grid.SetColumn(t, i);
            head.Children.Add(t);
        }
        var headBorder = new Border { Child = head, Margin = new Thickness(0, 0, 0, 2) };
        headBorder.Classes.Add("headerRow");
        DockPanel.SetDock(headBorder, Dock.Top);
        Children.Add(headBorder);

        _list = new ListBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),   // 둥글면 첫 줄 위쪽만 깎여 보인다
            ItemTemplate = new FuncDataTemplate<T>((item, _) =>
            {
                var g = new Grid { ColumnDefinitions = new ColumnDefinitions(_columns), ColumnSpacing = 12, Background = Brushes.Transparent };
                if (item == null) return g;
                var cs = cells(item);
                for (int i = 0; i < cs.Length; i++)
                {
                    Grid.SetColumn(cs[i], i);
                    cs[i].VerticalAlignment = VerticalAlignment.Center;
                    g.Children.Add(cs[i]);
                }
                g.DoubleTapped += (_, _) => RowDoubleClicked?.Invoke(item);
                g.PointerReleased += (s, e) =>
                {
                    if (e.InitialPressMouseButton == MouseButton.Right) RowContextRequested?.Invoke(item, g);
                };
                return g;
            }),
        };
        Children.Add(_list);
    }

    public void SetItems(IEnumerable<T> items) => _list.ItemsSource = items.ToList();
}
