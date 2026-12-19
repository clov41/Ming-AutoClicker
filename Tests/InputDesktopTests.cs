using Ming_AutoClicker.Helpers;
using Ming_AutoClicker.Services;

namespace Ming_AutoClicker.Tests;

internal static partial class Program
{
    static partial void AddInputDesktopTests(List<(string Name, Func<Task> Run)> tests)
    {
        tests.Add(("A locked desktop waits for input to return instead of failing", DesktopWaitRecovers));
        tests.Add(("A desktop that never returns fails with the locked-desktop reason", DesktopWaitGivesUp));
        tests.Add(("A short-lived permission refusal is retried until the move succeeds", TransientRefusalRecovers));
        tests.Add(("A lasting permission refusal still fails after the retry budget", PersistentRefusalFails));
    }

    /// <summary>锁屏期间定位失败，解锁后应自动继续，而不是中止宏。</summary>
    private static Task DesktopWaitRecovers()
    {
        var sender = new RefusedSender(refusedAttempts: 2, blockedByDesktop: true);
        var service = new MacroInputService(sender, desktopWaitMs: 5000, desktopProbeMs: 5);
        var notices = 0;
        service.InputDeferred += (_, _) => notices++;

        service.MoveTo(120, 240);

        Equal(3, sender.Positions.Count);
        Equal(1, notices);
        Equal((120, 240), sender.Positions[^1]);
        return Task.CompletedTask;
    }

    /// <summary>桌面一直不回来时不能无限等待，要带着明确原因报错。</summary>
    private static async Task DesktopWaitGivesUp()
    {
        var sender = new RefusedSender(refusedAttempts: int.MaxValue, blockedByDesktop: true);
        var service = new MacroInputService(sender, desktopWaitMs: 30, desktopProbeMs: 5);
        var notices = 0;
        service.InputDeferred += (_, _) => notices++;

        await Throws<InvalidOperationException>(() =>
        {
            service.MoveTo(10, 20);
            return Task.CompletedTask;
        });

        Equal(1, notices);
    }

    /// <summary>前台窗口短暂以更高权限运行时，密集重试应把这几百毫秒的拦截挡掉。</summary>
    private static Task TransientRefusalRecovers()
    {
        var sender = new RefusedSender(refusedAttempts: 2, blockedByDesktop: false);
        var service = new MacroInputService(sender,
            desktopWaitMs: 5000, desktopProbeMs: 5, refusedRetryMs: 500, refusedProbeMs: 5);
        var notices = 0;
        service.InputDeferred += (_, _) => notices++;

        service.MoveTo(300, 400);

        Equal(3, sender.Positions.Count);
        Equal(1, notices);
        Equal((300, 400), sender.Positions[^1]);
        return Task.CompletedTask;
    }

    /// <summary>权限确实不够时不能一直重试，预算用完就报错，交给用户决定是否提权。</summary>
    private static async Task PersistentRefusalFails()
    {
        var sender = new RefusedSender(refusedAttempts: int.MaxValue, blockedByDesktop: false);
        var service = new MacroInputService(sender,
            desktopWaitMs: 5000, desktopProbeMs: 5, refusedRetryMs: 40, refusedProbeMs: 5);

        await Throws<InvalidOperationException>(() =>
        {
            service.MoveTo(1, 2);
            return Task.CompletedTask;
        });
    }

    /// <summary>模拟 SetCursorPosition 被系统拒绝若干次后恢复。</summary>
    private sealed class RefusedSender : IMacroInputSender
    {
        private readonly int _refusedAttempts;
        private readonly bool _blockedByDesktop;

        public RefusedSender(int refusedAttempts, bool blockedByDesktop)
        {
            _refusedAttempts = refusedAttempts;
            _blockedByDesktop = blockedByDesktop;
        }

        public List<(int X, int Y)> Positions { get; } = new();

        public bool LastMoveBlockedByDesktop { get; private set; }

        public bool SetCursorPosition(int x, int y)
        {
            Positions.Add((x, y));
            var refused = Positions.Count <= _refusedAttempts;
            LastMoveBlockedByDesktop = refused && _blockedByDesktop;
            return !refused;
        }

        public uint SendInputs(Win32Api.INPUT[] inputs) => (uint)inputs.Length;

        public bool IsKeyDown(uint virtualKey) => false;
    }
}
