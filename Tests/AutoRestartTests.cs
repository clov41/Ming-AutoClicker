using Ming_AutoClicker.Helpers;
using Ming_AutoClicker.Models;
using Ming_AutoClicker.Services;

namespace Ming_AutoClicker.Tests;

internal static partial class Program
{
    static partial void AddAutoRestartTests(List<(string Name, Func<Task> Run)> tests)
    {
        tests.Add(("Search budget defaults to ten seconds", SearchBudgetDefaultsToTenSeconds));
        tests.Add(("Skip failed steps skips an ordinary image miss and continues", SkipFailedStepsAfterMiss));
        tests.Add(("Skip failed steps skips an unfinished search and continues", SkipFailedStepsAfterIncompleteSearch));
        tests.Add(("Multiple bound windows are closed and the macro restarts from the first step", SkipFailedStepsAfterMultipleWindows));
        tests.Add(("Multiple bound windows still stop the macro without the switch", MultipleWindowsStopWithoutSwitch));
        tests.Add(("Stop hotkey ends a macro while closing multiple bound windows", MultipleWindowsStopOnCancel));
        tests.Add(("Window closer ignores non-window scopes and missing windows", WindowCloserSkipsNonWindowAndMissing));
        tests.Add(("Skip failed steps skips configuration errors and continues", SkipFailedStepsAfterConfigurationError));
        tests.Add(("Skip failed steps skips a failing action and continues", SkipFailedStepsAfterActionFailure));
        tests.Add(("Skip failed steps never stops on repeated failures in a loop", SkipFailedStepsNeverStopsInLoop));
        tests.Add(("Stop hotkey still ends a skip-mode macro", SkipFailedStepsStopsOnUserCancel));
        tests.Add(("Without the switch a failed step stops the macro as before", SkipFailedStepsDisabledStops));
    }

    private static Task SearchBudgetDefaultsToTenSeconds()
    {
        using var fixture = new ImageExecutionFixture();
        Equal(10000, fixture.Matcher.MatchTimeoutMs);
        Equal(10000, ImageMatchService.DefaultMatchTimeoutMs);
        return Task.CompletedTask;
    }

    private static async Task SkipFailedStepsAfterMiss()
    {
        using var fixture = new ImageExecutionFixture();
        fixture.Action.NotFoundBehavior = ImageNotFoundBehavior.Stop;
        fixture.Executor.SkipFailedSteps = true;
        fixture.Frames.ShowTarget = false;

        var outcomes = new List<MacroStepOutcome>();
        var skippedMessages = new List<string>();
        fixture.Executor.ActionExecuted += (_, e) => outcomes.Add(e.Outcome);
        fixture.Executor.StepSkipped += (_, message) => skippedMessages.Add(message);

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(result.Success, result.Message);
        Sequence([MacroStepOutcome.Skipped, MacroStepOutcome.Completed], outcomes);
        Equal(1, skippedMessages.Count);
        Check(!string.IsNullOrWhiteSpace(skippedMessages[0]), "Skip message must explain what happened");
        Check(!fixture.Executor.IsRunning);
        // The failed step is skipped in place: no retry and no restart from the first step.
        Equal(1, fixture.Frames.Captures);
        Equal(1, fixture.Sender.Batches.Count);
    }

    private static async Task SkipFailedStepsAfterIncompleteSearch()
    {
        using var fixture = new ImageExecutionFixture();
        fixture.Action.NotFoundBehavior = ImageNotFoundBehavior.Stop;
        fixture.Action.TimeoutMs = 150;
        fixture.Executor.SkipFailedSteps = true;
        fixture.Frames.ShowTarget = false;
        // Capture outlives the 150 ms search budget, producing "search incomplete" (TimedOut).
        fixture.Frames.OnCapture = () => Thread.Sleep(220);

        MatchResult? failedMatch = null;
        var outcomes = new List<MacroStepOutcome>();
        var skippedMessages = new List<string>();
        fixture.Executor.ActionExecuted += (_, e) =>
        {
            outcomes.Add(e.Outcome);
            if (e.Outcome == MacroStepOutcome.Skipped) failedMatch = e.MatchResult;
        };
        fixture.Executor.StepSkipped += (_, message) => skippedMessages.Add(message);

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(result.Success, result.Message);
        Sequence([MacroStepOutcome.Skipped, MacroStepOutcome.Completed], outcomes);
        Equal(MatchFailureReason.TimedOut, failedMatch?.FailureReason);
        Equal(1, skippedMessages.Count);
        Equal(1, fixture.Frames.Captures);
        Equal(1, fixture.Sender.Batches.Count);
    }

    private static async Task SkipFailedStepsAfterMultipleWindows()
    {
        var closedScopes = new List<ImageSearchScope>();
        using var fixture = new ImageExecutionFixture((scope, _) =>
        {
            closedScopes.Add(scope.Clone());
            return Task.FromResult(2);
        });
        fixture.Action.SearchScope = new ImageSearchScope
        {
            Kind = ImageSearchScopeKind.Window,
            WindowProcessName = "demo",
            WindowClassName = "DemoWindow",
            WindowTitle = "Demo Title"
        };
        fixture.Executor.SkipFailedSteps = true;
        fixture.Frames.ScopeFailure = true;
        fixture.Frames.FailScopeOnce = true;
        fixture.Frames.ScopeFailureKey = "ImageScopeMultipleWindows";

        var events = new List<(string Kind, int Index, MacroStepOutcome Outcome)>();
        var restartMessages = new List<string>();
        fixture.Executor.ActionStarted += (_, e) => events.Add(("started", e.ActionIndex, e.Outcome));
        fixture.Executor.ActionExecuted += (_, e) => events.Add(("executed", e.ActionIndex, e.Outcome));
        fixture.Executor.MacroRestarting += (_, message) => restartMessages.Add(message);

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(result.Success, result.Message);
        Equal(1, closedScopes.Count);
        Equal(ImageSearchScopeKind.Window, closedScopes[0].Kind);
        Equal("demo", closedScopes[0].WindowProcessName);
        Equal("DemoWindow", closedScopes[0].WindowClassName);
        Equal("Demo Title", closedScopes[0].WindowTitle);
        Equal(1, restartMessages.Count);
        Check(restartMessages[0].Contains('2'), "Restart message should include how many windows were closed");
        // Step 1 fails with multiple windows, then the whole macro restarts from step 1
        // and this time succeeds before running step 2.
        Sequence([
            ("started", 0, MacroStepOutcome.Started),
            ("executed", 0, MacroStepOutcome.Skipped),
            ("started", 0, MacroStepOutcome.Started),
            ("executed", 0, MacroStepOutcome.Completed),
            ("started", 1, MacroStepOutcome.Started),
            ("executed", 1, MacroStepOutcome.Completed)
        ], events);
        Equal(1, fixture.Executor.CompletedLoopCount);
        Equal(2, fixture.Frames.Captures);
        Equal(1, fixture.Sender.Positions.Count);
        Sequence(new[] { Win32Api.INPUT_MOUSE, Win32Api.INPUT_KEYBOARD },
            fixture.Sender.Batches.Select(batch => batch[0].type));
    }

    private static async Task MultipleWindowsStopWithoutSwitch()
    {
        var closeCalls = 0;
        using var fixture = new ImageExecutionFixture((_, _) =>
        {
            closeCalls++;
            return Task.FromResult(1);
        });
        fixture.Action.SearchScope = new ImageSearchScope
        {
            Kind = ImageSearchScopeKind.Window,
            WindowProcessName = "demo",
            WindowClassName = "DemoWindow",
            WindowTitle = "Demo Title"
        };
        fixture.Frames.ScopeFailure = true;
        fixture.Frames.ScopeFailureKey = "ImageScopeMultipleWindows";

        var result = await fixture.Run(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] });
        Check(!result.Success);
        Equal(0, closeCalls);
        Equal(1, fixture.Frames.Captures);
        Equal(0, fixture.Sender.Batches.Count);
    }

    private static async Task MultipleWindowsStopOnCancel()
    {
        using var fixture = new ImageExecutionFixture((_, _) => Task.FromResult(3));
        fixture.Action.SearchScope = new ImageSearchScope
        {
            Kind = ImageSearchScopeKind.Window,
            WindowProcessName = "demo",
            WindowClassName = "DemoWindow",
            WindowTitle = "Demo Title"
        };
        fixture.Executor.SkipFailedSteps = true;
        fixture.Frames.ScopeFailure = true;
        fixture.Frames.ScopeFailureKey = "ImageScopeMultipleWindows";
        fixture.Executor.MacroRestarting += (_, _) => fixture.Executor.Stop();

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(!result.Success, "The stop hotkey must still end the macro");
        Equal(1, fixture.Frames.Captures);
        Equal(0, fixture.Sender.Batches.Count);
        Check(!fixture.Executor.IsRunning);
    }

    private static async Task WindowCloserSkipsNonWindowAndMissing()
    {
        Equal(0, await ImageSearchScopeService.CloseMatchingWindowsAsync(new ImageSearchScope
        {
            Kind = ImageSearchScopeKind.Desktop
        }));
        Equal(0, await ImageSearchScopeService.CloseMatchingWindowsAsync(new ImageSearchScope
        {
            Kind = ImageSearchScopeKind.Window,
            WindowProcessName = "no-such-process-for-zhidian-tests",
            WindowClassName = "NoSuchWindowClass",
            WindowTitle = "No Such Window Title"
        }));
    }

    private static async Task SkipFailedStepsAfterConfigurationError()
    {
        using var fixture = new ImageExecutionFixture();
        fixture.Executor.SkipFailedSteps = true;
        fixture.Frames.ScopeFailure = true;
        fixture.Frames.ScopeFailureKey = "ImageScopeInvalidRegion";

        var outcomes = new List<MacroStepOutcome>();
        fixture.Executor.ActionExecuted += (_, e) => outcomes.Add(e.Outcome);

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(result.Success, result.Message);
        Sequence([MacroStepOutcome.Skipped, MacroStepOutcome.Completed], outcomes);
        Equal(1, fixture.Sender.Batches.Count);
    }

    private static async Task SkipFailedStepsAfterActionFailure()
    {
        using var fixture = new ImageExecutionFixture();
        fixture.Executor.SkipFailedSteps = true;
        var missingPosition = new MouseClickAction
        {
            PositionSource = ClickPositionSource.Variable,
            VariableName = "missing_position"
        };

        var outcomes = new List<MacroStepOutcome>();
        fixture.Executor.ActionExecuted += (_, e) => outcomes.Add(e.Outcome);

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [missingPosition, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(result.Success, result.Message);
        Sequence([MacroStepOutcome.Skipped, MacroStepOutcome.Completed], outcomes);
        Equal(0, fixture.Sender.Positions.Count);
        Equal(1, fixture.Sender.Batches.Count);
    }

    private static async Task SkipFailedStepsNeverStopsInLoop()
    {
        using var fixture = new ImageExecutionFixture();
        fixture.Action.NotFoundBehavior = ImageNotFoundBehavior.Stop;
        fixture.Executor.SkipFailedSteps = true;
        fixture.Frames.ShowTarget = false;
        var missingPosition = new MouseClickAction
        {
            PositionSource = ClickPositionSource.Variable,
            VariableName = "missing_position"
        };

        var skipped = 0;
        fixture.Executor.StepSkipped += (_, _) => Interlocked.Increment(ref skipped);

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile
        {
            Actions = [fixture.Action, missingPosition, new KeyPressAction()],
            LoopEnabled = true,
            LoopCount = 2
        }));
        var result = await Verify(completed);
        Check(result.Success, result.Message);
        Equal(2, fixture.Executor.CompletedLoopCount);
        Equal(4, skipped);
        Equal(2, fixture.Sender.Batches.Count);
        Check(!fixture.Executor.IsRunning);
    }

    private static async Task SkipFailedStepsStopsOnUserCancel()
    {
        using var fixture = new ImageExecutionFixture();
        fixture.Executor.SkipFailedSteps = true;
        fixture.Frames.ShowTarget = false;

        fixture.Executor.ActionExecuted += (_, e) =>
        {
            if (e.Outcome == MacroStepOutcome.Skipped)
                fixture.Executor.Stop();
        };

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(!result.Success, "User stop must still end the macro");
        Equal(LocalizationService.Current.GetString("ExecutorCancelled"), result.Message);
        Check(!fixture.Executor.IsRunning);
        Equal(0, fixture.Sender.Batches.Count);
    }

    private static async Task SkipFailedStepsDisabledStops()
    {
        using var fixture = new ImageExecutionFixture();
        fixture.Action.NotFoundBehavior = ImageNotFoundBehavior.Stop;
        fixture.Frames.ShowTarget = false;

        var skipped = 0;
        fixture.Executor.StepSkipped += (_, _) => skipped++;

        var completed = Completion(fixture.Executor);
        Check(fixture.Executor.Start(new MacroProfile { Actions = [fixture.Action, new KeyPressAction()] }));
        var result = await Verify(completed);
        Check(!result.Success);
        Equal(0, skipped);
        Check(!fixture.Executor.IsRunning);
        Equal(1, fixture.Frames.Captures);
        Equal(0, fixture.Sender.Batches.Count);
    }

    /// <summary>等待完成事件，超时视为测试失败（避免执行逻辑卡住时测试挂起）。</summary>
    private static async Task<MacroExecutionEventArgs> Verify(Task<MacroExecutionEventArgs> completed)
    {
        return await completed.WaitAsync(TimeSpan.FromSeconds(20));
    }
}