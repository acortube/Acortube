using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Acortube.UI;

/// <summary>
/// 툴바의 '칩' 선택 버튼: 버튼에는 짧은 글(굵게)을, 펼친 목록에는 긴 설명을 보여준다.
/// </summary>
public sealed class ChipSelect : Button
{
    private readonly List<(string Long, object Data, string Short)> _items = new();
    private readonly TextBlock _label = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private int _index = -1;

    public event Action<ChipSelect>? SelectionChanged;

    public ChipSelect()
    {
        Classes.Add("chip");
        _label.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) AutomationProperties.SetName(this, _label.Text);
        };
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4,
            Children = { _label, Icons.Make("chevron", Look.Muted, 14) },
        };
        Click += (_, _) => Open();
    }

    protected override Type StyleKeyOverride => typeof(Button);

    public int Count => _items.Count;

    public void Clear()
    {
        _items.Clear();
        _index = -1;
        _label.Text = "";
    }

    public void Add(string longText, object data, string? shortText = null) =>
        _items.Add((longText, data, shortText ?? longText));

    public int FindData(object? data) => _items.FindIndex(i => Equals(i.Data, data));

    public int SelectedIndex
    {
        get => _index;
        set
        {
            if (value < 0 || value >= _items.Count) return;
            _index = value;
            _label.Text = _items[value].Short;
        }
    }

    public object? SelectedData => _index >= 0 && _index < _items.Count ? _items[_index].Data : null;

    /// <summary>값을 골라 놓고 알리지 않는다 (없으면 첫 항목).</summary>
    public void Select(object? data) => SelectedIndex = Math.Max(0, FindData(data));

    private void Open()
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        for (int i = 0; i < _items.Count; i++)
        {
            int idx = i;
            var mi = new MenuItem
            {
                Header = _items[i].Long, ToggleType = MenuItemToggleType.Radio, IsChecked = i == _index,
                GroupName = "chip",
            };
            mi.Click += (_, _) =>
            {
                if (idx == _index) return;
                SelectedIndex = idx;
                SelectionChanged?.Invoke(this);
            };
            flyout.Items.Add(mi);
        }
        flyout.ShowAt(this);
    }
}

/// <summary>글자 + 펼침 표시가 있는 칩 버튼 (누르면 창이나 메뉴를 연다).</summary>
public sealed class ChipButton : Button
{
    private readonly TextBlock _label = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };

    public ChipButton(int maxChars = 0)
    {
        Classes.Add("chip");
        if (maxChars > 0)
        {
            _label.MaxWidth = maxChars * 13;
            _label.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        _label.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty) AutomationProperties.SetName(this, _label.Text);
        };
        Content = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 4,
            Children = { _label, Icons.Make("chevron", Look.Muted, 14) },
        };
    }

    protected override Type StyleKeyOverride => typeof(Button);

    public string Text
    {
        get => _label.Text ?? "";
        set => _label.Text = value;
    }
}
