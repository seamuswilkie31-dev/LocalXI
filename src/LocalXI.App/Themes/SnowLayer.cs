using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace LocalXI.App.Themes;

/// <summary>
/// Small white dots drifting down over the window. Drawn in one pass by a single element, about 30 times a second,
/// and only while it is on and the window can be seen: minimised, hidden or turned off, the timer stops.
/// </summary>
public sealed class SnowLayer : FrameworkElement
{
    public static readonly DependencyProperty IsSnowingProperty = DependencyProperty.Register(
        nameof(IsSnowing), typeof(bool), typeof(SnowLayer), new PropertyMetadata(false, (d, _) => ((SnowLayer)d).UpdateRunning()));

    private const int FlakeCount = 70;

    private static readonly Brush[] Brushes = MakeBrushes();
    private readonly DispatcherTimer _timer;
    private readonly Random _random = new();
    private readonly Flake[] _flakes = new Flake[FlakeCount];
    private Window? _window;
    private DateTime _last;

    public SnowLayer()
    {
        IsHitTestVisible = false;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Step();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null)
            {
                _window.StateChanged += (_, _) => UpdateRunning();
                _window.IsVisibleChanged += (_, _) => UpdateRunning();
            }

            UpdateRunning();
        };
        Unloaded += (_, _) => _timer.Stop();
        // Spread the flakes again when the window first gets a size, or keep them inside it when it shrinks.
        SizeChanged += (_, e) => Scatter(onlyOutside: e.PreviousSize.Width >= 2);
    }

    public bool IsSnowing
    {
        get => (bool)GetValue(IsSnowingProperty);
        set => SetValue(IsSnowingProperty, value);
    }

    /// <summary>Whether it is animating now (for tests and the curious).</summary>
    public bool IsRunning => _timer.IsEnabled;

    private void UpdateRunning()
    {
        var run = IsSnowing && IsLoaded && _window is { IsVisible: true } && _window.WindowState != WindowState.Minimized;
        if (run && !_timer.IsEnabled)
        {
            if (_flakes[0].Size == 0 || ActualWidth < 2)
            {
                Scatter(onlyOutside: false);
            }

            _last = DateTime.UtcNow;
            _timer.Start();
        }
        else if (!run && _timer.IsEnabled)
        {
            _timer.Stop();
        }
        InvalidateVisual();
    }

    private void Scatter(bool onlyOutside)
    {
        for (var i = 0; i < _flakes.Length; i++)
        {
            if (!onlyOutside || _flakes[i].X > ActualWidth || _flakes[i].Y > ActualHeight)
            {
                _flakes[i] = NewFlake(_random.NextDouble() * Math.Max(1, ActualHeight));
            }
        }
    }

    private Flake NewFlake(double y)
    {
        var size = 1.5 + _random.NextDouble() * 3;
        return new Flake
        {
            X = _random.NextDouble() * Math.Max(1, ActualWidth),
            Y = y,
            Size = size,
            // Bigger flakes are nearer, so they fall faster.
            Speed = 18 + size * 9 + _random.NextDouble() * 10,
            Phase = _random.NextDouble() * Math.PI * 2,
            Shade = _random.Next(Brushes.Length),
        };
    }

    private void Step()
    {
        var now = DateTime.UtcNow;
        var seconds = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        for (var i = 0; i < _flakes.Length; i++)
        {
            ref var flake = ref _flakes[i];
            flake.Y += flake.Speed * seconds;
            flake.Phase += seconds * 1.2;
            flake.X += Math.Sin(flake.Phase) * 12 * seconds;
            if (flake.Y > ActualHeight + 6)
            {
                flake = NewFlake(-6);
            }
        }

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!IsSnowing)
        {
            return;
        }

        foreach (var flake in _flakes)
        {
            if (flake.Size > 0)
            {
                dc.DrawEllipse(Brushes[flake.Shade], null, new Point(flake.X, flake.Y), flake.Size, flake.Size);
            }
        }
    }

    private static Brush[] MakeBrushes()
    {
        var brushes = new Brush[3];
        byte[] alphas = [0x70, 0xA8, 0xE0];
        for (var i = 0; i < brushes.Length; i++)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alphas[i], 0xFF, 0xFF, 0xFF));
            brush.Freeze();
            brushes[i] = brush;
        }

        return brushes;
    }

    private struct Flake
    {
        public double X;
        public double Y;
        public double Size;
        public double Speed;
        public double Phase;
        public int Shade;
    }
}
