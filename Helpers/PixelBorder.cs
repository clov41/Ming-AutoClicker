using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ming_AutoClicker.Helpers;

/// <summary>
/// Border used across the app. Historically it painted staircase pixel corners; it now paints
/// crisp rounded corners with the same layout/border semantics so every view shares one
/// modern surface language without touching individual XAML templates.
/// </summary>
public sealed class PixelBorder : Border
{
    public static readonly DependencyProperty StepSizeProperty = DependencyProperty.Register(
        nameof(StepSize), typeof(double), typeof(PixelBorder),
        new FrameworkPropertyMetadata(4d, FrameworkPropertyMetadataOptions.AffectsRender),
        value => value is double size && double.IsFinite(size) && size >= 0);

    public double StepSize
    {
        get => (double)GetValue(StepSizeProperty);
        set => SetValue(StepSizeProperty, value);
    }

    public PixelBorder()
    {
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Unspecified);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var outer = new Rect(RenderSize);
        if (outer.Width <= 0 || outer.Height <= 0) return;

        var thickness = BorderThickness;
        var left = Math.Max(0, thickness.Left);
        var top = Math.Max(0, thickness.Top);
        var right = Math.Max(0, thickness.Right);
        var bottom = Math.Max(0, thickness.Bottom);

        // Keep an explicitly requested radius, otherwise derive a compact modern radius from
        // StepSize (legacy views never set CornerRadius).
        var requested = CornerRadius.TopLeft > 0 ? CornerRadius.TopLeft : Math.Max(6, StepSize * 2);
        var radius = Math.Min(requested, Math.Min(outer.Width, outer.Height) / 2);
        if (radius < 0) radius = 0;

        dc.DrawRoundedRectangle(Background, null, outer, radius, radius);

        if (BorderBrush == null) return;
        var thinnest = double.MaxValue;
        if (left > 0) thinnest = Math.Min(thinnest, left);
        if (top > 0) thinnest = Math.Min(thinnest, top);
        if (right > 0) thinnest = Math.Min(thinnest, right);
        if (bottom > 0) thinnest = Math.Min(thinnest, bottom);
        if (!double.IsFinite(thinnest) || thinnest <= 0) return;

        var pen = new Pen(BorderBrush, thinnest);
        var inset = thinnest / 2;
        var borderRect = new Rect(inset, inset,
            Math.Max(0, outer.Width - thinnest), Math.Max(0, outer.Height - thinnest));
        dc.DrawRoundedRectangle(null, pen, borderRect,
            Math.Max(0, radius - inset), Math.Max(0, radius - inset));
    }
}