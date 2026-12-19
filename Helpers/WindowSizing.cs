using System;
using System.Windows;
using Ming_AutoClicker.Models;

namespace Ming_AutoClicker.Helpers;

/// <summary>
/// 记住并恢复窗口尺寸。宏流程和录制列表往往很长，固定高度每次都要手动拖，
/// 这里把用户调好的尺寸写进设置文件，下次打开直接沿用。
/// </summary>
public static class WindowSizing
{
    private const double Margin = 24;

    /// <summary>
    /// 有上次记录的尺寸就沿用它，没有则按屏幕可用高度的比例铺开。
    /// 需在 XAML 的初始尺寸与最小尺寸都已生效后调用（InitializeComponent 之后）。
    /// </summary>
    public static void Restore(Window window, WindowSizeSettings? saved, double defaultShare = 0.9)
    {
        ArgumentNullException.ThrowIfNull(window);

        var work = SystemParameters.WorkArea;
        if (work.Height <= 0) return;

        var minWidth = window.MinWidth > 0 ? window.MinWidth : 320;
        var minHeight = window.MinHeight > 0 ? window.MinHeight : 240;
        var maxWidth = Math.Max(minWidth, work.Width - Margin);
        var maxHeight = Math.Max(minHeight, work.Height - Margin);

        if (saved is { HasValue: true })
        {
            // 换了更小的屏幕时不能超出桌面，这里连同最小尺寸一起收敛。
            window.Width = Math.Clamp(saved.Width, minWidth, maxWidth);
            window.Height = Math.Clamp(saved.Height, minHeight, maxHeight);
            if (saved.Maximized) window.WindowState = WindowState.Maximized;
            return;
        }

        window.Width = Math.Clamp(window.Width, minWidth, maxWidth);
        window.Height = Math.Clamp(work.Height * defaultShare, minHeight, maxHeight);
    }

    /// <summary>
    /// 取窗口当前的尺寸。最大化时取还原后的尺寸，最小化时没有可记的值。
    /// </summary>
    public static (double Width, double Height, bool Maximized)? Capture(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.WindowState == WindowState.Minimized) return null;

        var maximized = window.WindowState == WindowState.Maximized;
        var bounds = maximized
            ? window.RestoreBounds
            : new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight);

        return bounds.Width >= 1 && bounds.Height >= 1
            ? (bounds.Width, bounds.Height, maximized)
            : null;
    }
}
