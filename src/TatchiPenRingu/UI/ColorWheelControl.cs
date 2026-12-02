using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace TatchiPenRingu.UI;

/// <summary>
/// Interactive circular HSV Color Wheel control rendered directly via WriteableBitmap.
/// Fully supports Mouse, Windows Ink Stylus, AND Touch dragging inside ScrollViewers without
/// scroll/pan hijacking — tap or drag anywhere on the wheel to update all wheel styles live!
/// </summary>
public sealed class ColorWheelControl : Grid
{
    private const int BitmapPx = 240;
    private readonly WriteableBitmap _bitmap;
    private readonly Image _wheelImage;
    private readonly Canvas _overlayCanvas;
    private readonly Ellipse _ringFrame;
    private readonly Ellipse _selectorOuter;
    private readonly Ellipse _selectorInner;

    private double _hueDeg = 216.0;   // Default cobalt blue (#2574F5)
    private double _saturation = 0.85;
    private double _brightness = 0.96;
    private bool _isMouseDragging;
    private bool _isStylusDragging;
    private int? _activeTouchId;

    public event Action<Color, string>? ColorChanged;
    public event Action<Color, string>? ColorCommitted;

    public Color SelectedColor => HsvToRgb(_hueDeg, _saturation, _brightness);
    public string SelectedHex => FormatHex(SelectedColor);

    public double Brightness
    {
        get => _brightness;
        set
        {
            double clamped = Math.Clamp(value, 0.30, 1.0);
            if (Math.Abs(clamped - _brightness) < 0.002) return;
            _brightness = clamped;
            RedrawWheelBitmap();
            UpdateSelectorVisual();
        }
    }

    public ColorWheelControl()
    {
        Width = 172;
        Height = 172;
        Cursor = Cursors.Hand;
        // Alpha=1 guarantees 100% solid hit-testing across the entire control bounds in WPF
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        IsManipulationEnabled = false;
        Stylus.SetIsPressAndHoldEnabled(this, false);
        Stylus.SetIsFlicksEnabled(this, false);
        Stylus.SetIsTapFeedbackEnabled(this, false);
        Stylus.SetIsTouchFeedbackEnabled(this, false);

        _bitmap = new WriteableBitmap(BitmapPx, BitmapPx, 96, 96, PixelFormats.Bgra32, null);

        _wheelImage = new Image
        {
            Source = _bitmap,
            Stretch = Stretch.Uniform,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(_wheelImage, BitmapScalingMode.HighQuality);

        _ringFrame = new Ellipse
        {
            Stroke = new SolidColorBrush(Color.FromArgb(165, 180, 196, 218)),
            StrokeThickness = 1.6,
            IsHitTestVisible = false
        };

        _overlayCanvas = new Canvas
        {
            IsHitTestVisible = false
        };

        _selectorOuter = new Ellipse
        {
            Width = 20,
            Height = 20,
            Stroke = Brushes.White,
            StrokeThickness = 2.8,
            Fill = Brushes.Transparent
        };

        _selectorInner = new Ellipse
        {
            Width = 13,
            Height = 13,
            Stroke = new SolidColorBrush(Color.FromArgb(220, 15, 23, 42)),
            StrokeThickness = 1.3,
            Fill = new SolidColorBrush(SelectedColor)
        };

        _overlayCanvas.Children.Add(_selectorOuter);
        _overlayCanvas.Children.Add(_selectorInner);

        Children.Add(_wheelImage);
        Children.Add(_ringFrame);
        Children.Add(_overlayCanvas);

        RedrawWheelBitmap();
        SizeChanged += (_, _) => UpdateSelectorVisual();
        Loaded += (_, _) => UpdateSelectorVisual();
    }

    public void SetColorFromHex(string? hex, bool raiseEvent = false)
    {
        var color = ActionRingWindow.ParseHex(hex ?? "#2574F5", Color.FromRgb(37, 116, 245));
        var (h, s, v) = RgbToHsv(color);
        _hueDeg = h;
        _saturation = s;
        _brightness = Math.Clamp(v, 0.30, 1.0);
        RedrawWheelBitmap();
        UpdateSelectorVisual();
        if (raiseEvent)
            ColorChanged?.Invoke(SelectedColor, SelectedHex);
    }

    public void SetBrightness(double value, bool raiseEvent)
    {
        double clamped = Math.Clamp(value, 0.30, 1.0);
        if (Math.Abs(clamped - _brightness) < 0.002) return;
        _brightness = clamped;
        RedrawWheelBitmap();
        UpdateSelectorVisual();
        if (raiseEvent)
            ColorChanged?.Invoke(SelectedColor, SelectedHex);
    }

    // --- Direct Stylus Support (prevents ScrollViewer hijacking when dragging with pen!) ---
    protected override void OnStylusDown(StylusDownEventArgs e)
    {
        base.OnStylusDown(e);
        _isStylusDragging = true;
        CaptureStylus();
        UpdateFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnStylusMove(StylusEventArgs e)
    {
        base.OnStylusMove(e);
        if (_isStylusDragging && !e.InAir)
        {
            UpdateFromPoint(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnStylusUp(StylusEventArgs e)
    {
        base.OnStylusUp(e);
        if (_isStylusDragging)
        {
            _isStylusDragging = false;
            ReleaseStylusCapture();
            ColorCommitted?.Invoke(SelectedColor, SelectedHex);
            e.Handled = true;
        }
    }

    // --- Direct Touch Support (prevents ScrollViewer pan hijacking on touchscreen!) ---
    protected override void OnTouchDown(TouchEventArgs e)
    {
        base.OnTouchDown(e);
        _activeTouchId = e.TouchDevice.Id;
        CaptureTouch(e.TouchDevice);
        UpdateFromPoint(e.GetTouchPoint(this).Position);
        e.Handled = true;
    }

    protected override void OnTouchMove(TouchEventArgs e)
    {
        base.OnTouchMove(e);
        if (_activeTouchId == e.TouchDevice.Id)
        {
            UpdateFromPoint(e.GetTouchPoint(this).Position);
            e.Handled = true;
        }
    }

    protected override void OnTouchUp(TouchEventArgs e)
    {
        base.OnTouchUp(e);
        if (_activeTouchId == e.TouchDevice.Id)
        {
            _activeTouchId = null;
            ReleaseTouchCapture(e.TouchDevice);
            ColorCommitted?.Invoke(SelectedColor, SelectedHex);
            e.Handled = true;
        }
    }

    // --- Direct Mouse Support ---
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (_isStylusDragging || _activeTouchId.HasValue) return;
        _isMouseDragging = true;
        CaptureMouse();
        UpdateFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_isMouseDragging && e.LeftButton == MouseButtonState.Pressed)
        {
            UpdateFromPoint(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_isMouseDragging)
        {
            _isMouseDragging = false;
            ReleaseMouseCapture();
            ColorCommitted?.Invoke(SelectedColor, SelectedHex);
            e.Handled = true;
        }
    }

    public void PickNormalizedPoint(double normX, double normY)
    {
        double w = ActualWidth > 10 ? ActualWidth : Width;
        double h = ActualHeight > 10 ? ActualHeight : Height;
        UpdateFromPoint(new Point(normX * w, normY * h));
        ColorCommitted?.Invoke(SelectedColor, SelectedHex);
    }

    private void UpdateFromPoint(Point pt)
    {
        double w = ActualWidth > 10 ? ActualWidth : Width;
        double h = ActualHeight > 10 ? ActualHeight : Height;
        double cx = w * 0.5;
        double cy = h * 0.5;
        double radius = Math.Min(cx, cy) - 2.0;
        if (radius <= 2.0) return;

        double dx = pt.X - cx;
        double dy = pt.Y - cy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double sat = Math.Clamp(dist / radius, 0.0, 1.0);
        double angleDeg = Math.Atan2(dy, dx) * (180.0 / Math.PI);
        if (angleDeg < 0) angleDeg += 360.0;

        _hueDeg = angleDeg;
        _saturation = sat;
        UpdateSelectorVisual();

        var col = SelectedColor;
        ColorChanged?.Invoke(col, FormatHex(col));
    }

    private void UpdateSelectorVisual()
    {
        double w = ActualWidth > 10 ? ActualWidth : Width;
        double h = ActualHeight > 10 ? ActualHeight : Height;
        double cx = w * 0.5;
        double cy = h * 0.5;
        double radius = Math.Min(cx, cy) - 3.0;
        if (radius <= 2.0) return;

        double rad = _hueDeg * (Math.PI / 180.0);
        double px = cx + (_saturation * radius) * Math.Cos(rad);
        double py = cy + (_saturation * radius) * Math.Sin(rad);

        Canvas.SetLeft(_selectorOuter, px - _selectorOuter.Width * 0.5);
        Canvas.SetTop(_selectorOuter, py - _selectorOuter.Height * 0.5);
        Canvas.SetLeft(_selectorInner, px - _selectorInner.Width * 0.5);
        Canvas.SetTop(_selectorInner, py - _selectorInner.Height * 0.5);
        _selectorInner.Fill = new SolidColorBrush(SelectedColor);
    }

    private void RedrawWheelBitmap()
    {
        int stride = BitmapPx * 4;
        byte[] pixels = new byte[BitmapPx * stride];
        double half = BitmapPx * 0.5;
        double radius = half - 2.0;

        for (int y = 0; y < BitmapPx; y++)
        {
            double dy = (y + 0.5) - half;
            for (int x = 0; x < BitmapPx; x++)
            {
                double dx = (x + 0.5) - half;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                int idx = y * stride + x * 4;

                if (dist > radius + 1.0)
                {
                    pixels[idx + 3] = 0;
                    continue;
                }

                double alpha = dist > radius - 0.5
                    ? Math.Clamp((radius + 1.0 - dist) / 1.5, 0.0, 1.0)
                    : 1.0;

                double sat = Math.Clamp(dist / radius, 0.0, 1.0);
                double hue = Math.Atan2(dy, dx) * (180.0 / Math.PI);
                if (hue < 0) hue += 360.0;

                var c = HsvToRgb(hue, sat, _brightness);
                byte a = (byte)Math.Round(alpha * 255.0);
                pixels[idx + 0] = (byte)((c.B * a) / 255);
                pixels[idx + 1] = (byte)((c.G * a) / 255);
                pixels[idx + 2] = (byte)((c.R * a) / 255);
                pixels[idx + 3] = a;
            }
        }

        _bitmap.WritePixels(new Int32Rect(0, 0, BitmapPx, BitmapPx), pixels, stride, 0);
    }

    public static Color HsvToRgb(double hueDeg, double sat, double val)
    {
        hueDeg = ((hueDeg % 360.0) + 360.0) % 360.0;
        sat = Math.Clamp(sat, 0.0, 1.0);
        val = Math.Clamp(val, 0.0, 1.0);

        double c = val * sat;
        double x = c * (1.0 - Math.Abs(((hueDeg / 60.0) % 2.0) - 1.0));
        double m = val - c;

        double r1, g1, b1;
        if (hueDeg < 60) (r1, g1, b1) = (c, x, 0);
        else if (hueDeg < 120) (r1, g1, b1) = (x, c, 0);
        else if (hueDeg < 180) (r1, g1, b1) = (0, c, x);
        else if (hueDeg < 240) (r1, g1, b1) = (0, x, c);
        else if (hueDeg < 300) (r1, g1, b1) = (x, 0, c);
        else (r1, g1, b1) = (c, 0, x);

        return Color.FromRgb(
            (byte)Math.Round((r1 + m) * 255.0),
            (byte)Math.Round((g1 + m) * 255.0),
            (byte)Math.Round((b1 + m) * 255.0));
    }

    public static (double HueDeg, double Saturation, double Value) RgbToHsv(Color c)
    {
        double r = c.R / 255.0;
        double g = c.G / 255.0;
        double b = c.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double h = 0.0;
        if (delta > 1e-6)
        {
            if (Math.Abs(max - r) < 1e-6) h = 60.0 * (((g - b) / delta) % 6.0);
            else if (Math.Abs(max - g) < 1e-6) h = 60.0 * (((b - r) / delta) + 2.0);
            else h = 60.0 * (((r - g) / delta) + 4.0);
            if (h < 0) h += 360.0;
        }

        double s = max <= 1e-6 ? 0.0 : delta / max;
        return (h, s, max);
    }

    public static string FormatHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
