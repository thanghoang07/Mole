using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DonDia;

/// <summary>
/// Two-tier disk capacity bar: top tier shows the whole drive to scale (with a 4 px minimum
/// for the reclaimable slice); bottom tier magnifies the previewed segments with two diagonal
/// connectors from the reclaimable slice.
/// </summary>
public sealed class DiskBar : FrameworkElement
{
    private const double TopHeight = 18d;
    private const double ConnectorHeight = 16d;
    private const double BottomHeight = 38d;
    private const double TotalHeight = TopHeight + ConnectorHeight + BottomHeight;
    private const double MinLabelWidth = 64d;
    private const double LabelPadX = 6d;
    private const double CornerRadius = 6d;
    private const double DefaultWidth = 320d;

    private static readonly Duration ReleaseDuration = new(TimeSpan.FromMilliseconds(400));

    private static readonly Pen InkPen = Freeze(new Pen(Palette.Ink, 1d));
    private static readonly Pen ConnectorPen = Freeze(new Pen(Palette.InkSoft, 1d));
    private static readonly Pen DashedPen = Freeze(new Pen(Palette.InkSoft, 1d)
    {
        DashStyle = new DashStyle(new[] { 4d, 3d }, 0d)
    });

    private static readonly Typeface LabelTypeface = new(
        new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface SizeTypeface = new(
        new FontFamily("Bahnschrift, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public static readonly DependencyProperty DriveProperty = DependencyProperty.Register(
        nameof(Drive),
        typeof(DriveSpace),
        typeof(DiskBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments),
        typeof(IReadOnlyList<DiskSegment>),
        typeof(DiskBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsReleasedProperty = DependencyProperty.Register(
        nameof(IsReleased),
        typeof(bool),
        typeof(DiskBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, OnIsReleasedChanged));

    private static readonly DependencyProperty ReleaseProgressProperty = DependencyProperty.Register(
        nameof(ReleaseProgress),
        typeof(double),
        typeof(DiskBar),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public DiskBar()
    {
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        ClipToBounds = true;
    }

    public DriveSpace? Drive
    {
        get => (DriveSpace?)GetValue(DriveProperty);
        set => SetValue(DriveProperty, value);
    }

    public IReadOnlyList<DiskSegment>? Segments
    {
        get => (IReadOnlyList<DiskSegment>?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public bool IsReleased
    {
        get => (bool)GetValue(IsReleasedProperty);
        set => SetValue(IsReleasedProperty, value);
    }

    private double ReleaseProgress
    {
        get => (double)GetValue(ReleaseProgressProperty);
        set => SetValue(ReleaseProgressProperty, value);
    }

    private static void OnIsReleasedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (DiskBar)d;
        bool oldValue = (bool)e.OldValue;
        bool newValue = (bool)e.NewValue;
        if (!newValue)
        {
            bar.BeginAnimation(ReleaseProgressProperty, null);
            bar.ReleaseProgress = 0d;
            return;
        }
        if (!oldValue)
        {
            if (SystemParameters.ClientAreaAnimation)
            {
                var animation = new DoubleAnimation(0d, 1d, ReleaseDuration)
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                };
                bar.BeginAnimation(ReleaseProgressProperty, animation);
            }
            else
            {
                bar.BeginAnimation(ReleaseProgressProperty, null);
                bar.ReleaseProgress = 1d;
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsInfinity(availableSize.Width) || double.IsNaN(availableSize.Width)
            ? DefaultWidth
            : Math.Max(0d, availableSize.Width);
        double height = HasVisibleSegments() ? TotalHeight : TopHeight;
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0d || height <= 0d) return;

        double radius = Math.Min(CornerRadius, width / 2d);
        var drive = Drive;
        DiskBarLayout? layout = null;
        SolidColorBrush? reclaimBrush = null;

        dc.PushClip(RoundedRectGeometry(new Rect(0d, 0d, width, TopHeight), radius));
        try
        {
            dc.DrawRectangle(Palette.Free, null, new Rect(0d, 0d, width, TopHeight));

            if (drive != null && drive.Total > 0L)
            {
                var segments = Segments ?? Array.Empty<DiskSegment>();
                layout = DiskBarLayout.Compute(drive, segments, width);
                reclaimBrush = ReclaimBrush(ReleaseProgress);

                if (layout.UsedWidth > 0d)
                    dc.DrawRectangle(Palette.Used, null, new Rect(0d, 0d, layout.UsedWidth, TopHeight));

                if (layout.ReclaimWidth > 0d)
                {
                    dc.DrawRectangle(reclaimBrush, null, new Rect(layout.UsedWidth, 0d, layout.ReclaimWidth, TopHeight));

                    double minEdge = Math.Min(0.5d, width / 2d);
                    double maxEdge = Math.Max(minEdge, width - 0.5d);
                    double leftEdge = Math.Clamp(layout.UsedWidth, minEdge, maxEdge);
                    double rightEdge = Math.Clamp(layout.UsedWidth + layout.ReclaimWidth, minEdge, maxEdge);
                    dc.DrawLine(InkPen, new Point(leftEdge, 0d), new Point(leftEdge, TopHeight));
                    dc.DrawLine(InkPen, new Point(rightEdge, 0d), new Point(rightEdge, TopHeight));
                }
            }
        }
        finally
        {
            dc.Pop();
        }

        if (layout == null || layout.Parts.Count == 0) return;

        double bottomTop = TopHeight + ConnectorHeight;
        double minConnectorX = radius;
        double maxConnectorX = Math.Max(minConnectorX, width - radius);
        double leftConnectorStart = Math.Clamp(layout.UsedWidth, minConnectorX, maxConnectorX);
        double rightConnectorStart = Math.Clamp(layout.UsedWidth + layout.ReclaimWidth, minConnectorX, maxConnectorX);
        dc.DrawLine(ConnectorPen, new Point(leftConnectorStart, TopHeight), new Point(minConnectorX, bottomTop));
        dc.DrawLine(ConnectorPen, new Point(rightConnectorStart, TopHeight), new Point(maxConnectorX, bottomTop));

        dc.PushClip(RoundedRectGeometry(new Rect(0d, bottomTop, width, BottomHeight), radius));
        try
        {
            for (int i = 0; i < layout.Parts.Count; i++)
            {
                var part = layout.Parts[i];
                if (part.Width <= 0d) continue;

                if (part.Segment.Selected)
                {
                    dc.DrawRectangle(reclaimBrush!, null, new Rect(part.X, bottomTop, part.Width, BottomHeight));
                    if (i > 0 && layout.Parts[i - 1].Segment.Selected)
                        dc.DrawLine(InkPen, new Point(part.X, bottomTop), new Point(part.X, bottomTop + BottomHeight));
                }
                else if (part.Width > 1d)
                {
                    var outlineRect = new Rect(part.X + 0.5d, bottomTop + 0.5d, part.Width - 1d, BottomHeight - 1d);
                    bool roundLeft = part.X <= 0.001d;
                    bool roundRight = part.X + part.Width >= width - 0.001d;
                    if (roundLeft || roundRight)
                    {
                        double strokeRadius = Math.Max(0d, radius - 0.5d);
                        double maxXRadius = roundLeft && roundRight ? outlineRect.Width / 2d : outlineRect.Width;
                        double effectiveRadius = Math.Min(strokeRadius, Math.Min(maxXRadius, outlineRect.Height / 2d));
                        if (effectiveRadius > 0d)
                        {
                            dc.DrawGeometry(
                                null,
                                DashedPen,
                                RoundedOutlineGeometry(outlineRect, roundLeft ? effectiveRadius : 0d, roundRight ? effectiveRadius : 0d));
                        }
                        else
                        {
                            dc.DrawRectangle(null, DashedPen, outlineRect);
                        }
                    }
                    else
                    {
                        dc.DrawRectangle(null, DashedPen, outlineRect);
                    }
                }
                else
                {
                    double cx = part.X + part.Width / 2d;
                    dc.DrawLine(DashedPen, new Point(cx, bottomTop), new Point(cx, bottomTop + BottomHeight));
                }
            }
        }
        finally
        {
            dc.Pop();
        }

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var culture = CultureInfo.CurrentCulture;

        for (int i = 0; i < layout.Parts.Count; i++)
        {
            var part = layout.Parts[i];
            if (part.Width < MinLabelWidth) continue;

            double maxTextWidth = part.Width - LabelPadX * 2d;
            var textBrush = part.Segment.Selected ? Palette.Ink : Palette.InkSoft;

            var labelText = new FormattedText(
                part.Segment.Label ?? "",
                culture,
                FlowDirection.LeftToRight,
                LabelTypeface,
                12d,
                textBrush,
                dpi)
            {
                MaxTextWidth = maxTextWidth,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };

            var sizeText = new FormattedText(
                Format.Bytes(part.Segment.Bytes),
                culture,
                FlowDirection.LeftToRight,
                SizeTypeface,
                12d,
                textBrush,
                dpi)
            {
                MaxTextWidth = maxTextWidth,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis
            };

            double textTop = bottomTop + Math.Max(2d, (BottomHeight - labelText.Height - sizeText.Height) / 2d);
            double textX = part.X + LabelPadX;
            dc.DrawText(labelText, new Point(textX, textTop));
            dc.DrawText(sizeText, new Point(textX, textTop + labelText.Height));
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new DiskBarAutomationPeer(this);

    private bool HasVisibleSegments()
    {
        var segments = Segments;
        if (segments == null) return false;
        for (int i = 0; i < segments.Count; i++)
            if (segments[i].Bytes > 0) return true;
        return false;
    }

    private static SolidColorBrush ReclaimBrush(double progress)
    {
        if (progress <= 0d) return Palette.Reclaimable;
        if (progress >= 1d) return Palette.Free;

        var from = Palette.Reclaimable.Color;
        var to = Palette.Free.Color;
        double t = Math.Clamp(progress, 0d, 1d);
        byte r = (byte)Math.Round(from.R + (to.R - from.R) * t);
        byte g = (byte)Math.Round(from.G + (to.G - from.G) * t);
        byte b = (byte)Math.Round(from.B + (to.B - from.B) * t);
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static RectangleGeometry RoundedRectGeometry(Rect rect, double radius)
    {
        var geometry = new RectangleGeometry(rect, radius, radius);
        geometry.Freeze();
        return geometry;
    }

    private static StreamGeometry RoundedOutlineGeometry(Rect rect, double leftRadius, double rightRadius)
    {
        double left = rect.Left;
        double top = rect.Top;
        double right = rect.Right;
        double bottom = rect.Bottom;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(left + leftRadius, top), isFilled: false, isClosed: true);

            if (right - rightRadius > left + leftRadius)
                ctx.LineTo(new Point(right - rightRadius, top), isStroked: true, isSmoothJoin: false);
            if (rightRadius > 0d)
                ctx.ArcTo(new Point(right, top + rightRadius), new Size(rightRadius, rightRadius), 0d, false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);

            if (bottom - rightRadius > top + rightRadius)
                ctx.LineTo(new Point(right, bottom - rightRadius), isStroked: true, isSmoothJoin: false);
            if (rightRadius > 0d)
                ctx.ArcTo(new Point(right - rightRadius, bottom), new Size(rightRadius, rightRadius), 0d, false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);

            if (right - rightRadius > left + leftRadius)
                ctx.LineTo(new Point(left + leftRadius, bottom), isStroked: true, isSmoothJoin: false);
            if (leftRadius > 0d)
                ctx.ArcTo(new Point(left, bottom - leftRadius), new Size(leftRadius, leftRadius), 0d, false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);

            if (bottom - leftRadius > top + leftRadius)
                ctx.LineTo(new Point(left, top + leftRadius), isStroked: true, isSmoothJoin: false);
            if (leftRadius > 0d)
                ctx.ArcTo(new Point(left + leftRadius, top), new Size(leftRadius, leftRadius), 0d, false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: true);
        }
        geometry.Freeze();
        return geometry;
    }

    private static Pen Freeze(Pen pen)
    {
        pen.Freeze();
        return pen;
    }

    private sealed class DiskBarAutomationPeer : FrameworkElementAutomationPeer
    {
        public DiskBarAutomationPeer(DiskBar owner) : base(owner) { }

        protected override string GetClassNameCore() => nameof(DiskBar);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;

        protected override string GetNameCore()
        {
            var explicitName = base.GetNameCore();
            if (!string.IsNullOrEmpty(explicitName)) return explicitName;
            var bar = (DiskBar)Owner;
            return bar.Drive == null
                ? ""
                : DiskBarLayout.Describe(bar.Drive, bar.Segments ?? Array.Empty<DiskSegment>());
        }
    }
}
