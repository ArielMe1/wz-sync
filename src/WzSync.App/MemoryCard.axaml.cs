using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace WzSync.App;

/// <summary>The memory slider: its range follows this computer and the recommended amount is marked on it.</summary>
public partial class MemoryCard : UserControl
{
    private const double ThumbWidth = 18;
    private int minimum = MemoryPlan.Minimum, maximum = MemoryPlan.Minimum + 1, recommended = MemoryPlan.Minimum;
    private bool configuring;

    internal event Action<int>? Changed;

    public MemoryCard()
    {
        InitializeComponent();
        MemorySliderControl.PropertyChanged += (_, args) =>
        {
            if (args.Property == RangeBase.ValueProperty) MemorySlider_ValueChanged();
        };
        SliderHost.SizeChanged += (_, _) => Layout();
    }

    public string Title { get => TitleText.Text ?? ""; set => TitleText.Text = value; }

    internal int Value => (int)Math.Round(MemorySliderControl.Value);

    internal void Configure(int totalGiB, int value)
    {
        configuring = true;
        minimum = MemoryPlan.Minimum;
        maximum = MemoryPlan.Maximum(totalGiB);
        recommended = MemoryPlan.Recommended(totalGiB);
        MemorySliderControl.Minimum = minimum;
        MemorySliderControl.Maximum = Math.Max(maximum, minimum + 1);
        MemorySliderControl.IsEnabled = maximum > minimum;
        MemorySliderControl.Value = MemoryPlan.Clamp(value, totalGiB);
        RecommendedText.Text = $"Recommended  {recommended} GB";
        NoteText.Text = $"Your {MachineName} has {totalGiB} GB. The slider stops at {maximum} GB so {WzStandalone.GamePlatform.SystemName} keeps {MemoryPlan.KeepFree} GB.";
        ValueText.Text = $"{Value} GB";
        configuring = false;
        Layout();
    }

    // Windows players read "PC" as before; elsewhere "computer".
    private static string MachineName => OperatingSystem.IsWindows() ? "PC" : "computer";

    internal void SetValue(int value)
    {
        configuring = true;
        MemorySliderControl.Value = Math.Clamp(value, minimum, maximum);
        ValueText.Text = $"{Value} GB";
        configuring = false;
    }

    private void MemorySlider_ValueChanged()
    {
        if (ValueText is null) return;
        ValueText.Text = $"{Value} GB";
        if (!configuring) Changed?.Invoke(Value);
    }

    private double X(int gb)
    {
        var track = Math.Max(0, SliderHost.Bounds.Width - ThumbWidth);
        var span = Math.Max(1, maximum - minimum);
        return ThumbWidth / 2 + (gb - minimum) / (double)span * track;
    }

    private void Layout()
    {
        if (SliderHost.Bounds.Width <= 0) return;
        var x = X(recommended);
        RecommendedPill.Measure(Size.Infinity);
        Canvas.SetLeft(RecommendedPill, Math.Clamp(x - RecommendedPill.DesiredSize.Width / 2, 0,
            Math.Max(0, SliderHost.Bounds.Width - RecommendedPill.DesiredSize.Width)));
        Canvas.SetTop(RecommendedPill, 0);
        Canvas.SetLeft(RecommendedLine, x - 1);
        Canvas.SetTop(RecommendedLine, 26);

        TickLayer.Children.Clear();
        var ticks = new List<int>();
        for (var gb = minimum; gb < maximum; gb += 4) ticks.Add(gb);
        if (ticks.Count > 0 && maximum - ticks[^1] < 2) ticks.RemoveAt(ticks.Count - 1);
        ticks.Add(maximum);
        var muted = this.FindResource("Muted") as IBrush;
        foreach (var gb in ticks)
        {
            var tx = X(gb);
            var tick = new Rectangle { Width = 1, Height = 5, Fill = muted };
            Canvas.SetLeft(tick, tx); Canvas.SetTop(tick, 50);
            var label = new TextBlock { Text = $"{gb} GB", FontSize = 10, Foreground = muted };
            label.Measure(Size.Infinity);
            Canvas.SetLeft(label, tx - label.DesiredSize.Width / 2); Canvas.SetTop(label, 57);
            TickLayer.Children.Add(tick); TickLayer.Children.Add(label);
        }
    }
}
