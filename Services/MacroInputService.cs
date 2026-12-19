using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Ming_AutoClicker.Helpers;
using Ming_AutoClicker.Models;

namespace Ming_AutoClicker.Services;

/// <summary>Separates native input from macro sequencing so tests never send desktop input.</summary>
public interface IMacroInputSender
{
    uint SendInputs(Win32Api.INPUT[] inputs);
    bool SetCursorPosition(int x, int y);
    bool IsKeyDown(uint virtualKey);

    /// <summary>最近一次定位失败是否因为当前桌面不可用（锁屏、UAC 提示）。</summary>
    bool LastMoveBlockedByDesktop { get; }
}

public sealed class Win32MacroInputSender : IMacroInputSender
{
    /// <summary>
    /// 光标读回允许的误差（像素）。系统缩放与坐标取整会让读回值差 1~2 像素，
    /// 这并不表示光标没有移动到位。
    /// </summary>
    private const int CursorTolerance = 2;

    /// <summary>DWM 切换动画或高负载时首次落位可能被丢弃，重试一次即可恢复。</summary>
    private const int MoveAttempts = 3;

    private const int MoveRetryDelayMs = 20;

    /// <summary>最近一次定位失败的原因，供上层拼进提示。</summary>
    public string? LastMoveFailure { get; private set; }

    /// <summary>最近一次失败是否来自锁屏或 UAC 安全桌面，这类状态会自行恢复。</summary>
    public bool LastMoveBlockedByDesktop { get; private set; }

    public uint SendInputs(Win32Api.INPUT[] inputs) =>
        Win32Api.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Win32Api.INPUT>());

    public bool SetCursorPosition(int x, int y)
    {
        LastMoveFailure = null;
        LastMoveBlockedByDesktop = false;
        for (var attempt = 1; attempt <= MoveAttempts; attempt++)
        {
            if (Win32Api.SetCursorPos(x, y))
            {
                if (Win32Api.GetCursorPos(out var actual) &&
                    Math.Abs(actual.X - x) <= CursorTolerance && Math.Abs(actual.Y - y) <= CursorTolerance)
                    return true;

                // 光标停在别处：多为 ClipCursor 生效（全屏程序、远程桌面、虚拟机窗口）
                // 或坐标落在所有显示器之外，被系统夹到了最近的边界。
                LastMoveFailure = LocalizationService.Current.Format(
                    "MacroInputMoveClamped", x, y, actual.X, actual.Y);

                // 有程序把鼠标锁在自己的窗口里时，光标根本到不了块外。
                // 解除一次再重试，让点击能落到用户真正指定的坐标上。
                if (attempt == 1) ReleaseClip();
            }
            else
            {
                var error = Marshal.GetLastWin32Error();
                // 5 = ERROR_ACCESS_DENIED。锁屏、UAC 提示会切到安全桌面，此时无法定位光标；
                // 前台窗口以更高权限运行时也是同一个错误码。用输入桌面是否可用来区分：
                // 前者会随用户回到桌面自行恢复，后者只能靠提升本进程权限解决。
                LastMoveBlockedByDesktop = error == 5 && !DesktopStateProbe.IsInputDesktopAvailable();
                if (LastMoveBlockedByDesktop)
                {
                    LastMoveFailure = LocalizationService.Current.Format("MacroInputDesktopLocked", x, y);
                }
                else
                {
                    var owner = DesktopStateProbe.DescribeForegroundProcess();
                    LastMoveFailure = string.IsNullOrEmpty(owner)
                        ? LocalizationService.Current.Format("MacroInputMoveRefused", x, y, error)
                        : LocalizationService.Current.Format("MacroInputMoveRefusedBy", x, y, error, owner);
                }
            }

            if (attempt < MoveAttempts) Thread.Sleep(MoveRetryDelayMs);
        }
        return false;
    }

    public bool IsKeyDown(uint virtualKey) => (Win32Api.GetAsyncKeyState((int)virtualKey) & 0x8000) != 0;

    /// <summary>
    /// 光标被限制在比整个桌面更小的矩形内时，解除这次限制。
    /// 桌面没有任何限制时保持原样，不打扰目标程序。
    /// </summary>
    private static void ReleaseClip()
    {
        try
        {
            if (!Win32Api.GetClipCursor(out var clip)) return;
            var (left, top, width, height) = Win32Api.GetVirtualScreenBounds();
            if (width <= 0 || height <= 0) return;
            var coversDesktop = clip.Left <= left && clip.Top <= top &&
                clip.Right >= left + width && clip.Bottom >= top + height;
            if (!coversDesktop) Win32Api.ClipCursor(IntPtr.Zero);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // 非 Windows 环境没有 user32，仅测试会走到这里。
        }
    }
}

public sealed class MacroInputService
{
    private static readonly uint[] ModifierVirtualKeys = { 0xA2, 0xA3, 0xA4, 0xA5, 0xA0, 0xA1, 0x5B, 0x5C };

    /// <summary>锁屏或 UAC 提示通常几十秒内就会消失，等这么久仍没恢复才放弃。</summary>
    private const int DefaultDesktopWaitMs = 10 * 60 * 1000;

    private const int DefaultDesktopProbeMs = 400;

    /// <summary>
    /// 前台被更高权限的窗口短暂占用时，拦截往往只持续几百毫秒（弹窗、气泡、通知）。
    /// 先密集重试一小段时间，可以把这类瞬态情况挡掉。
    /// </summary>
    private const int DefaultRefusedRetryMs = 3000;

    private const int DefaultRefusedProbeMs = 120;

    private readonly IMacroInputSender _sender;
    private readonly int _desktopWaitMs;
    private readonly int _desktopProbeMs;
    private readonly int _refusedRetryMs;
    private readonly int _refusedProbeMs;

    /// <summary>输入被系统暂时挡住时触发一次，供界面提示当前正在等待。</summary>
    public event EventHandler<string>? InputDeferred;

    public MacroInputService(IMacroInputSender? sender = null,
        int desktopWaitMs = DefaultDesktopWaitMs, int desktopProbeMs = DefaultDesktopProbeMs,
        int refusedRetryMs = DefaultRefusedRetryMs, int refusedProbeMs = DefaultRefusedProbeMs)
    {
        _sender = sender ?? new Win32MacroInputSender();
        _desktopWaitMs = Math.Max(0, desktopWaitMs);
        _desktopProbeMs = Math.Max(1, desktopProbeMs);
        _refusedRetryMs = Math.Max(0, refusedRetryMs);
        _refusedProbeMs = Math.Max(1, refusedProbeMs);
    }

    public void MoveTo(int x, int y, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_sender.SetCursorPosition(x, y))
        {
            if (RetryRefusedMove(x, y, cancellationToken)) return;

            var detail = _sender is Win32MacroInputSender native ? native.LastMoveFailure : null;
            throw new InvalidOperationException(DescribeMoveFailure(x, y, detail));
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// 错误码 5 有两个来源，都会自行消失，但持续时间差很多：安全桌面（锁屏、UAC 提示）
    /// 可能持续数分钟；前台窗口权限更高通常只有几百毫秒。按来源选不同的重试预算，
    /// 中途检测到安全桌面时单向延长。期间随时可以停止；停止热键在安全桌面上收不到，
    /// 回到桌面后立即生效。
    /// </summary>
    private bool RetryRefusedMove(int x, int y, CancellationToken cancellationToken)
    {
        var desktopLocked = _sender.LastMoveBlockedByDesktop;
        var deadline = Environment.TickCount64 + (desktopLocked ? _desktopWaitMs : _refusedRetryMs);
        InputDeferred?.Invoke(this, LocalizationService.Current.GetString(
            desktopLocked ? "MacroInputWaitingDesktop" : "MacroInputWaitingPermission"));

        while (Environment.TickCount64 < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Thread.Sleep(desktopLocked ? _desktopProbeMs : _refusedProbeMs);
            if (_sender.SetCursorPosition(x, y))
            {
                cancellationToken.ThrowIfCancellationRequested();
                return true;
            }

            if (_sender.LastMoveBlockedByDesktop && !desktopLocked)
            {
                // 重试过程中又锁屏了，按安全桌面的预算继续等。
                desktopLocked = true;
                deadline = Math.Max(deadline, Environment.TickCount64 + _desktopWaitMs);
                InputDeferred?.Invoke(this, LocalizationService.Current.GetString("MacroInputWaitingDesktop"));
            }
        }
        return false;
    }

    /// <summary>
    /// 区分“坐标根本不在桌面上”和“系统拒绝了移动”，避免两者都报同一句无从下手的话。
    /// </summary>
    private static string DescribeMoveFailure(int x, int y, string? detail)
    {
        try
        {
            var (left, top, width, height) = Win32Api.GetVirtualScreenBounds();
            if (width > 0 && height > 0 &&
                (x < left || y < top || x >= left + width || y >= top + height))
            {
                return LocalizationService.Current.Format("MacroInputMoveOutOfBounds",
                    x, y, left, top, left + width - 1, top + height - 1);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // 非 Windows 环境（仅测试）没有 user32，跳过边界判断。
        }

        return detail == null
            ? LocalizationService.Current.Format("MacroInputMoveFailed", x, y)
            : LocalizationService.Current.Format("MacroInputMoveFailedDetail", x, y, detail);
    }

    /// <summary>Moves and clicks without an intervening delay; partial sends always release the button.</summary>
    public Task ClickAsync(int x, int y, bool rightButton, CancellationToken cancellationToken = default)
    {
        MoveTo(x, y, cancellationToken);

        var down = new Win32Api.INPUT
        {
            type = Win32Api.INPUT_MOUSE,
            U = new Win32Api.InputUnion
            {
                mi = new Win32Api.MOUSEINPUT
                {
                    dwFlags = rightButton ? Win32Api.MOUSEEVENTF_RIGHTDOWN : Win32Api.MOUSEEVENTF_LEFTDOWN,
                    dwExtraInfo = Win32Api.InputMarker
                }
            }
        };
        var up = down;
        up.U.mi.dwFlags = rightButton ? Win32Api.MOUSEEVENTF_RIGHTUP : Win32Api.MOUSEEVENTF_LEFTUP;
        var needsRelease = true;
        Exception? failure = null;
        try
        {
            var sent = _sender.SendInputs(new[] { down, up });
            needsRelease = sent != 0 && sent != 2;
            if (sent != 2) throw InputFailure(sent, 2);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception ex) { failure = ex; }
        finally
        {
            if (needsRelease)
            {
                try
                {
                    var sent = _sender.SendInputs(new[] { up });
                    if (sent != 1) throw InputFailure(sent, 1);
                }
                catch (Exception releaseError)
                {
                    failure = new AggregateException(failure ?? releaseError, releaseError);
                }
            }
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        return Task.CompletedTask;
    }

    public async Task ScrollAsync(MouseScrollAction action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        action = action.Clone();
        Validate(action);
        cancellationToken.ThrowIfCancellationRequested();

        if (action.PositionMode == ScrollPositionMode.Coordinates)
        {
            MoveTo(action.X, action.Y, cancellationToken);
            // Give the target window time to observe the cursor position before routing the wheel event.
            await Task.Delay(50, cancellationToken).ConfigureAwait(false);
        }

        var delta = checked(action.Notches * 120);
        if (action.Direction is ScrollDirection.Down or ScrollDirection.Left) delta = -delta;
        var input = new Win32Api.INPUT
        {
            type = Win32Api.INPUT_MOUSE,
            U = new Win32Api.InputUnion
            {
                mi = new Win32Api.MOUSEINPUT
                {
                    dwFlags = action.Direction is ScrollDirection.Left or ScrollDirection.Right
                        ? Win32Api.MOUSEEVENTF_HWHEEL : Win32Api.MOUSEEVENTF_WHEEL,
                    mouseData = unchecked((uint)delta),
                    dwExtraInfo = Win32Api.InputMarker
                }
            }
        };
        // A held startup modifier must not turn wheel input into Ctrl+wheel zoom or Shift+wheel.
        await WaitForReleasedKeysAsync(null, cancellationToken).ConfigureAwait(false);
        var sent = _sender.SendInputs(new[] { input });
        if (sent != 1) throw InputFailure(sent, 1);
        cancellationToken.ThrowIfCancellationRequested();
    }

    public async Task PressKeyAsync(KeyPressAction action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        action = action.Clone();
        Validate(action);
        cancellationToken.ThrowIfCancellationRequested();

        await WaitForReleasedKeysAsync(action.VirtualKey, cancellationToken).ConfigureAwait(false);

        var downInputs = new List<Win32Api.INPUT>();
        if (action.Modifiers.HasFlag(KeyModifiers.Control)) downInputs.Add(KeyInput(0xA2));
        if (action.Modifiers.HasFlag(KeyModifiers.Alt)) downInputs.Add(KeyInput(0xA4));
        if (action.Modifiers.HasFlag(KeyModifiers.Shift)) downInputs.Add(KeyInput(0xA0));
        if (action.Modifiers.HasFlag(KeyModifiers.Windows)) downInputs.Add(KeyInput(0x5B, extended: true));
        downInputs.Add(KeyInput(action.VirtualKey, MacroKeyCatalog.IsExtended(action.VirtualKey)));

        var inputs = downInputs.Concat(downInputs.AsEnumerable().Reverse().Select(KeyUp)).ToArray();
        cancellationToken.ThrowIfCancellationRequested();

        // A throwing sender cannot report a prefix count. Until it returns, conservatively assume
        // every key may have gone down, so a failure cannot bypass release attempts.
        var pending = new List<Win32Api.INPUT>(downInputs);
        Exception? failure = null;
        var releaseFailures = new List<Exception>();
        try
        {
            var sent = _sender.SendInputs(inputs);
            if (sent <= inputs.Length)
            {
                pending.Clear();
                for (var i = 0; i < sent; i++)
                {
                    var input = inputs[i];
                    if ((input.U.ki.dwFlags & Win32Api.KEYEVENTF_KEYUP) == 0)
                        pending.Add(input);
                    else
                        pending.RemoveAll(key => key.U.ki.wVk == input.U.ki.wVk);
                }
            }
            if (sent != inputs.Length) throw InputFailure(sent, inputs.Length);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            // Cleanup deliberately ignores cancellation and attempts every remaining key even
            // if an earlier key-up fails. Retain each original key's extended/scancode flags.
            for (var i = pending.Count - 1; i >= 0; i--)
            {
                try
                {
                    var sent = _sender.SendInputs(new[] { KeyUp(pending[i]) });
                    if (sent != 1) releaseFailures.Add(InputFailure(sent, 1));
                }
                catch (Exception ex)
                {
                    releaseFailures.Add(ex);
                }
            }
        }

        if (releaseFailures.Count != 0)
        {
            if (failure != null) releaseFailures.Insert(0, failure);
            throw new InvalidOperationException(LocalizationService.Current.GetString("MacroInputReleaseFailed"),
                new AggregateException(releaseFailures));
        }
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static Win32Api.INPUT KeyInput(uint virtualKey, bool extended = false) => new()
    {
        type = Win32Api.INPUT_KEYBOARD,
        U = new Win32Api.InputUnion
        {
            ki = new Win32Api.KEYBDINPUT
            {
                wVk = (ushort)virtualKey,
                dwFlags = extended ? Win32Api.KEYEVENTF_EXTENDEDKEY : 0,
                dwExtraInfo = Win32Api.InputMarker
            }
        }
    };

    private static Win32Api.INPUT KeyUp(Win32Api.INPUT input)
    {
        input.U.ki.dwFlags |= Win32Api.KEYEVENTF_KEYUP;
        return input;
    }

    private static InvalidOperationException InputFailure(uint sent, int expected) =>
        new(LocalizationService.Current.Format("MacroInputSendFailed", sent, expected));

    private async Task WaitForReleasedKeysAsync(uint? mainKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Leave physical key state untouched, including keys held by the startup gesture.
        while (ModifierVirtualKeys.Any(_sender.IsKeyDown) ||
               (mainKey.HasValue && _sender.IsKeyDown(mainKey.Value)))
        {
            await Task.Delay(20, cancellationToken).ConfigureAwait(false);
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    private static void Validate(MacroAction action)
    {
        if (!MacroActionValidator.TryValidate(action, out var error))
            throw new ArgumentException(error, nameof(action));
    }
}
