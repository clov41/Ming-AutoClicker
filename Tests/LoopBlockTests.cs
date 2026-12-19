using Ming_AutoClicker.Models;
using Ming_AutoClicker.Services;

namespace Ming_AutoClicker.Tests;

internal static partial class Program
{
    static partial void AddLoopBlockTests(List<(string Name, Func<Task> Run)> tests)
    {
        tests.Add(("Loop block repeats the enclosed steps", LoopRepeatsSteps));
        tests.Add(("Nested loop blocks multiply their iteration counts", NestedLoopBlocks));
        tests.Add(("A loop block inside a called macro repeats on every call", LoopInsideCalledMacro));
        tests.Add(("Unbalanced loop markers stop the macro before any input", UnbalancedLoopRejected));
        tests.Add(("An endless loop block can still be stopped", EndlessLoopStoppable));
        tests.Add(("Editor wraps selected steps and unwraps when a marker is removed", EditorLoopWrap));
    }

    private static LoopBlockAction LoopStart(int count, int intervalMs = 0) =>
        new() { Part = LoopPart.Start, LoopCount = count, IntervalMs = intervalMs };

    private static LoopBlockAction LoopEnd() => new() { Part = LoopPart.End };

    private static KeyPressAction Key(char key) => new() { VirtualKey = key };

    private static async Task<(MacroExecutionEventArgs Result, string Keys)> RunMacroKeys(
        MacroProfile profile, Action<MacroExecutor, MacroExecutionEventArgs>? onStep = null, params MacroProfile[] library)
    {
        var sender = new FakeInputSender();
        using var capture = new ScreenCaptureService();
        using var match = new ImageMatchService(capture);
        using var executor = new MacroExecutor(match, capture, new MacroInputService(sender));
        if (onStep != null) executor.ActionExecuted += (_, step) => onStep(executor, step);
        var completed = Completion(executor);
        Check(MacroExecutionPlan.TryCreate(profile, library.Prepend(profile), [], _ => "", out var plan, out var error), error);
        Check(executor.Start(plan!));
        var result = await completed;
        return (result, new string(sender.Batches.Select(batch => (char)batch[0].U.ki.wVk).ToArray()));
    }

    private static async Task LoopRepeatsSteps()
    {
        var profile = new MacroProfile();
        profile.Actions.Add(LoopStart(3));
        profile.Actions.Add(Key('A'));
        profile.Actions.Add(new WaitAction { WaitSeconds = 0 });
        profile.Actions.Add(Key('B'));
        profile.Actions.Add(LoopEnd());
        profile.Actions.Add(Key('C'));

        var (result, keys) = await RunMacroKeys(profile);
        Check(result.Success, result.Message);
        Equal("ABABABC", keys);
    }

    private static async Task NestedLoopBlocks()
    {
        var profile = new MacroProfile();
        profile.Actions.Add(LoopStart(2));
        profile.Actions.Add(LoopStart(2));
        profile.Actions.Add(Key('X'));
        profile.Actions.Add(LoopEnd());
        profile.Actions.Add(Key('Y'));
        profile.Actions.Add(LoopEnd());

        var (result, keys) = await RunMacroKeys(profile);
        Check(result.Success, result.Message);
        Equal("XXYXXY", keys);
    }

    private static async Task LoopInsideCalledMacro()
    {
        var child = new MacroProfile { Name = "Child" };
        child.Actions.Add(LoopStart(2));
        child.Actions.Add(Key('X'));
        child.Actions.Add(LoopEnd());

        var root = new MacroProfile { Name = "Parent" };
        root.Actions.Add(new ExecuteMacroAction { TargetMacroId = child.Id, Mode = MacroTransferMode.Call });
        root.Actions.Add(Key('Y'));
        root.Actions.Add(new ExecuteMacroAction { TargetMacroId = child.Id, Mode = MacroTransferMode.Call });

        var (result, keys) = await RunMacroKeys(root, null, child);
        Check(result.Success, result.Message);
        Equal("XXYXX", keys);
    }

    private static async Task UnbalancedLoopRejected()
    {
        // 只有开始、没有结束：预检必须直接拦下，不能先注入任何输入。
        var broken = new MacroProfile();
        broken.Actions.Add(LoopStart(2));
        broken.Actions.Add(Key('A'));

        var sender = new FakeInputSender();
        using var capture = new ScreenCaptureService();
        using var match = new ImageMatchService(capture);
        using var executor = new MacroExecutor(match, capture, new MacroInputService(sender));
        var completed = Completion(executor);
        Check(!executor.Start(broken));
        var result = await completed;
        Check(!result.Success);
        Equal(0, sender.Batches.Count);
        Check(result.Message.Contains(LocalizationService.Current.GetString("MacroLoopMissingEnd"), StringComparison.Ordinal),
            result.Message);

        // 多出来的结束标记同样被拦下。
        var extraEnd = new MacroProfile();
        extraEnd.Actions.Add(Key('A'));
        extraEnd.Actions.Add(LoopEnd());
        Check(!MacroExecutionPlan.TryCreate(extraEnd, [extraEnd], [], _ => "", out _, out var error));
        Check(error.Contains(LocalizationService.Current.GetString("MacroLoopUnexpectedEnd"), StringComparison.Ordinal), error);
    }

    private static async Task EndlessLoopStoppable()
    {
        var profile = new MacroProfile();
        profile.Actions.Add(LoopStart(0, 5));
        profile.Actions.Add(Key('A'));
        profile.Actions.Add(LoopEnd());

        var iterations = 0;
        var (result, keys) = await RunMacroKeys(profile, (executor, step) =>
        {
            if (step.Action is not KeyPressAction) return;
            if (++iterations < 4) return;
            executor.Stop();
        });
        Check(!result.Success);
        Equal(LocalizationService.Current.GetString("ExecutorCancelled"), result.Message);
        Check(iterations >= 4, "循环应当一直运行到被停止");
        Equal(iterations, keys.Length);
    }

    private static Task EditorLoopWrap()
    {
        using var fixture = new EditorFixture();
        var vm = fixture.ViewModel;
        vm.AddWaitActionCommand.Execute(null);
        vm.AddKeyPressActionCommand.Execute(null);
        vm.AddWaitActionCommand.Execute(null);
        var steps = vm.Actions.ToArray();

        vm.SetSelectedActions([steps[0], steps[1]]);
        vm.AddLoopBlockCommand.Execute(null);

        Equal(5, vm.Actions.Count);
        var start = (LoopBlockAction)vm.Actions[0];
        Equal(LoopPart.Start, start.Part);
        var end = (LoopBlockAction)vm.Actions[3];
        Equal(LoopPart.End, end.Part);
        Check(ReferenceEquals(steps[0], vm.Actions[1]) && ReferenceEquals(steps[1], vm.Actions[2]));
        Check(ReferenceEquals(start, vm.SelectedAction));

        vm.LoopRepeatCount = 4;
        vm.LoopBlockIntervalMs = 250;
        Equal(4, start.LoopCount);
        Equal(250, start.IntervalMs);
        Check(vm.Actions[0].Description.Contains("4", StringComparison.Ordinal), vm.Actions[0].Description);

        // 删除任一标记只拆掉循环，块内步骤必须留下。
        vm.SelectedAction = end;
        vm.RemoveActionCommand.Execute(null);
        Equal(3, vm.Actions.Count);
        Check(vm.Actions.All(action => action is not LoopBlockAction));
        Check(ReferenceEquals(steps[0], vm.Actions[0]));
        return Task.CompletedTask;
    }
}
