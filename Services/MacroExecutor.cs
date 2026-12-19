using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Ming_AutoClicker.Helpers;
using Ming_AutoClicker.Models;

namespace Ming_AutoClicker.Services
{
    /// <summary>
    /// 宏执行状态
    /// </summary>
    public enum MacroExecutionState
    {
        Idle,
        Running,
        Paused,
        Stopped,
        Completed
    }

    public enum MacroStepOutcome
    {
        Completed,
        Started,
        Skipped,
        RoundEnded,
        /// <summary>被调用的宏提前结束，控制权已交还调用处。</summary>
        CallEnded,
        Failed
    }

    /// <summary>
    /// 宏执行事件参数
    /// </summary>
    public class MacroExecutionEventArgs : EventArgs
    {
        public string RootMacroId { get; set; } = string.Empty;
        public string MacroName { get; set; } = string.Empty;
        public string MacroPath { get; set; } = string.Empty;
        public MacroStepOutcome Outcome { get; set; }

        internal MacroExecutionEventArgs WithResult(MacroStepOutcome outcome, string message,
            MatchResult? matchResult = null, string? rootMacroId = null, bool recoverable = false)
        {
            var result = (MacroExecutionEventArgs)MemberwiseClone();
            result.Outcome = outcome;
            result.Success = outcome is MacroStepOutcome.Completed or MacroStepOutcome.Skipped
                or MacroStepOutcome.RoundEnded or MacroStepOutcome.CallEnded;
            result.Message = message;
            result.MatchResult = matchResult ?? MatchResult;
            result.RootMacroId = rootMacroId ?? RootMacroId;
            result.Recoverable = recoverable;
            return result;
        }

        /// <summary>
        /// 当前执行的动作
        /// </summary>
        public MacroAction? Action { get; set; }

        /// <summary>
        /// 动作索引
        /// </summary>
        public int ActionIndex { get; set; }

        /// <summary>
        /// 执行结果
        /// </summary>
        public bool Success { get; set; }

        /// <summary>
        /// 结果消息
        /// </summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// 找图或找色步骤的匹配结果
        /// </summary>
        public MatchResult? MatchResult { get; set; }

        /// <summary>
        /// 本次失败是否属于运行时问题（仅作诊断信息，不再影响「出错时跳过本步」的行为）。
        /// </summary>
        public bool Recoverable { get; set; }
    }

    /// <summary>
    /// 宏执行器 - 负责执行宏配置中的动作序列
    /// </summary>
    public class MacroExecutor : IDisposable
    {
        /// <summary>
        /// 「调用后返回」允许的最大嵌套层数。两个宏互相调用且没有退出条件时，每轮都会
        /// 多压一层，这里在内存被耗尽之前停下并给出提示。
        /// </summary>
        internal const int MaxCallDepth = 1000;

        private readonly ImageMatchService _imageMatchService;
        private readonly ColorSearchService _colorSearchService;
        private readonly MacroInputService _inputService;
        private readonly Func<ImageSearchScope, CancellationToken, Task<int>> _closeMatchingWindows;
        
        private Task? _executionTask;
        private CancellationTokenSource? _cancellationTokenSource;
        private readonly object _lockObject = new();
        
        private volatile MacroProfile? _currentProfile;
        private volatile MacroProfile? _rootProfile;
        private volatile bool _isPaused;
        private bool _disposed;

        /// <summary>
        /// 当前执行状态
        /// </summary>
        public MacroExecutionState State { get; private set; } = MacroExecutionState.Idle;

        /// <summary>
        /// 是否正在运行
        /// </summary>
        public bool IsRunning => State is MacroExecutionState.Running or MacroExecutionState.Paused;

        /// <summary>
        /// 是否已暂停
        /// </summary>
        public bool IsPaused => _isPaused;

        /// <summary>
        /// 当前执行的宏配置
        /// </summary>
        public MacroProfile? CurrentProfile => _currentProfile;
        public string? RootMacroId => _rootProfile?.Id;

        /// <summary>
        /// 当前执行的动作索引
        /// </summary>
        public int CurrentActionIndex { get; private set; }

        /// <summary>
        /// 已完成的循环次数
        /// </summary>
        public int CompletedLoopCount { get; private set; }

        /// <summary>
        /// 动作执行完成事件
        /// </summary>
        public event EventHandler<MacroExecutionEventArgs>? ActionExecuted;
        public event EventHandler<MacroExecutionEventArgs>? ActionStarted;

        /// <summary>
        /// 宏执行完成事件
        /// </summary>
        public event EventHandler<MacroExecutionEventArgs>? ExecutionCompleted;

        /// <summary>
        /// 状态变更事件
        /// </summary>
        public event EventHandler<MacroExecutionState>? StateChanged;

        /// <summary>
        /// 输入被锁屏或 UAC 提示暂时挡住、正在等待恢复时触发，供界面提示。
        /// </summary>
        public event EventHandler<string>? InputDeferred;

        /// <summary>
        /// 开启「出错时跳过本步」后，某一步失败不会结束宏：该步骤记为已跳过，
        /// 继续执行下一步。只有用户主动停止才会真正结束。
        /// 消息供界面显示在状态栏，不改变运行状态。
        /// </summary>
        public event EventHandler<string>? StepSkipped;

        /// <summary>
        /// 开启「出错时跳过本步」后，检测到多个窗口同时符合绑定条件时触发：
        /// 已关闭这些窗口，宏即将从第一步重新开始运行。
        /// </summary>
        public event EventHandler<string>? MacroRestarting;

        /// <summary>
        /// 找图匹配超时时间（毫秒）
        /// </summary>
        public int FindImageTimeoutMs { get; set; } = 30000;

        /// <summary>
        /// 找图检查间隔（毫秒）
        /// </summary>
        public int FindImageIntervalMs { get; set; } = 200;

        /// <summary>
        /// 开启后，宏运行中遇到的任何会导致宏停止的失败（搜索未完成、绑定窗口不唯一或缺失、
        /// 找图/找色未找到、区域或模板错误、动作异常、调用层数超限等）都不会结束宏：
        /// 当前步骤记为已跳过，继续执行下一步。只有用户主动停止才会真正结束。
        /// 对应设置项 <c>AutoRestartOnFailure</c>（保留原字段名以兼容旧版 settings.json）。
        /// </summary>
        public bool SkipFailedSteps { get; set; }

        public MacroExecutor(ImageMatchService imageMatchService, ScreenCaptureService screenCaptureService,
            MacroInputService? inputService = null, ColorSearchService? colorSearchService = null,
            Func<ImageSearchScope, CancellationToken, Task<int>>? closeMatchingWindows = null)
        {
            _imageMatchService = imageMatchService ?? throw new ArgumentNullException(nameof(imageMatchService));
            ArgumentNullException.ThrowIfNull(screenCaptureService);
            _colorSearchService = colorSearchService ?? new ColorSearchService(new DesktopImageFrameSource(screenCaptureService));
            _inputService = inputService ?? new MacroInputService();
            _inputService.InputDeferred += (_, message) => InputDeferred?.Invoke(this, message);
            _closeMatchingWindows = closeMatchingWindows ?? ImageSearchScopeService.CloseMatchingWindowsAsync;
        }

        /// <summary>
        /// 启动宏执行
        /// </summary>
        /// <param name="profile">宏配置</param>
        /// <returns>是否启动成功</returns>
        public bool Start(MacroProfile profile)
        {
            ArgumentNullException.ThrowIfNull(profile);
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!MacroExecutionPlan.TryPrepare(profile, [profile], [], _ => string.Empty, out var plan, out var failure))
            {
                OnExecutionCompleted(failure);
                return false;
            }
            return Start(plan);
        }

        public bool Start(MacroExecutionPlan plan)
        {
            ArgumentNullException.ThrowIfNull(plan);
            lock (_lockObject)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_executionTask != null && !_executionTask.IsCompleted)
                {
                    return false;
                }

                _cancellationTokenSource?.Dispose();
                _rootProfile = _currentProfile = plan.Entry;
                _cancellationTokenSource = new CancellationTokenSource();
                var cancellationToken = _cancellationTokenSource.Token;
                _isPaused = false;
                CurrentActionIndex = 0;
                CompletedLoopCount = 0;

                SetState(MacroExecutionState.Running);
                // Always enter ExecuteAsync so an immediate stop still publishes completion.
                _executionTask = Task.Run(() => ExecuteAsync(plan, cancellationToken));
                return true;
            }
        }

        /// <summary>
        /// 停止宏执行
        /// </summary>
        public void Stop()
        {
            lock (_lockObject)
            {
                if (State != MacroExecutionState.Running && State != MacroExecutionState.Paused)
                {
                    return;
                }

                _cancellationTokenSource?.Cancel();
            }
        }

        /// <summary>
        /// 暂停宏执行
        /// </summary>
        public void Pause()
        {
            lock (_lockObject)
            {
                if (State != MacroExecutionState.Running)
                {
                    return;
                }

                _isPaused = true;
                SetState(MacroExecutionState.Paused);
            }
        }

        /// <summary>
        /// 恢复宏执行
        /// </summary>
        public void Resume()
        {
            lock (_lockObject)
            {
                if (State != MacroExecutionState.Paused)
                {
                    return;
                }

                _isPaused = false;
                SetState(MacroExecutionState.Running);
            }
        }

        /// <summary>
        /// 切换暂停/恢复状态
        /// </summary>
        public void TogglePause()
        {
            if (IsPaused)
            {
                Resume();
            }
            else if (IsRunning)
            {
                Pause();
            }
        }

        /// <summary>
        /// 执行宏。单步失败由 RunSessionAsync 在开启「出错时跳过本步」时直接跳过；
        /// 这里兜底处理会话级的意外异常，确保开启该开关后宏不会因为错误而停止。
        /// </summary>
        private async Task ExecuteAsync(MacroExecutionPlan plan, CancellationToken cancellationToken)
        {
            var strings = LocalizationService.Current;
            while (true)
            {
                MacroExecutionEventArgs result;
                try
                {
                    result = await RunSessionAsync(plan, cancellationToken);
                }
                catch (RestartMacroException)
                {
                    // 多窗口绑定：匹配窗口已全部请求关闭，丢弃当前进度，从根宏第一步重新开始。
                    _rootProfile = _currentProfile = plan.Entry;
                    CurrentActionIndex = 0;
                    CompletedLoopCount = 0;
                    try
                    {
                        await Task.Delay(50, cancellationToken);
                        await WaitForResumeAsync(cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        var cancelled = new MacroExecutionEventArgs
                        {
                            RootMacroId = plan.Entry.Id,
                            MacroName = MacroExecutionPlan.DisplayName(plan.Entry),
                            MacroPath = MacroExecutionPlan.DisplayName(plan.Entry)
                        };
                        Finish(cancelled.WithResult(MacroStepOutcome.Failed,
                            strings.GetString("ExecutorCancelled")), cancellationToken);
                        return;
                    }
                    continue;
                }
                if (cancellationToken.IsCancellationRequested || !SkipFailedSteps ||
                    result.Outcome != MacroStepOutcome.Failed)
                {
                    Finish(result, cancellationToken);
                    return;
                }

                // 兜底：极少数会话级异常未归入单步失败，也不停止宏，稍作让步后重新开始。
                StepSkipped?.Invoke(this, strings.Format("ExecutorSessionRestarted", result.Message));
                _rootProfile = _currentProfile = plan.Entry;
                CurrentActionIndex = 0;
                CompletedLoopCount = 0;
                try
                {
                    await Task.Delay(50, cancellationToken);
                    await WaitForResumeAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Finish(result, cancellationToken);
                    return;
                }
            }
        }

        /// <summary>完整运行一遍宏；失败时返回结果，由开关决定是跳过本步还是结束。</summary>
        private async Task<MacroExecutionEventArgs> RunSessionAsync(MacroExecutionPlan plan, CancellationToken cancellationToken)
        {
            var strings = LocalizationService.Current;
            var root = plan.Entry;
            var stack = new List<ExecutionFrame> { new(root) };
            var lastStep = new MacroExecutionEventArgs
            {
                RootMacroId = root.Id,
                MacroName = MacroExecutionPlan.DisplayName(root),
                MacroPath = MacroExecutionPlan.DisplayName(root)
            };
            MacroExecutionEventArgs? earlyEnd = null;
            try
            {
                while (true)
                {
                    await WaitForResumeAsync(cancellationToken);

                    var frame = stack[^1];
                    _currentProfile = frame.Profile;
                    if (frame.NextStep == frame.Profile.Actions.Count)
                    {
                        if (stack.Count > 1)
                        {
                            stack.RemoveAt(stack.Count - 1);
                            var caller = stack[^1];
                            _currentProfile = caller.Profile;
                            CurrentActionIndex = caller.NextStep - 1;
                            lastStep = caller.StartedCall!.WithResult(MacroStepOutcome.Completed,
                                caller.StartedCall.Action!.GetDescription());
                            caller.StartedCall = null;
                            OnActionExecuted(lastStep);
                            continue;
                        }

                        CompletedLoopCount++;
                        if (!root.LoopEnabled || root.LoopCount > 0 && CompletedLoopCount >= root.LoopCount)
                        {
                            var message = strings.Format(earlyEnd == null ? "ExecutorCompleted" : "ExecutorCompletedEarly",
                                CompletedLoopCount);
                            var completion = earlyEnd == null ? lastStep.WithResult(MacroStepOutcome.Completed, message)
                                : earlyEnd.WithResult(MacroStepOutcome.RoundEnded,
                                    strings.Format("MacroExecutionContext", earlyEnd.MacroPath, message));
                            return completion;
                        }

                        if (root.LoopIntervalMs > 0)
                            await Task.Delay(root.LoopIntervalMs, cancellationToken);
                        frame.NextStep = 0;
                        frame.Positions.Clear();
                        frame.Loops.Clear();
                        earlyEnd = null;
                        continue;
                    }

                    CurrentActionIndex = frame.NextStep++;
                    var action = frame.Profile.Actions[CurrentActionIndex];
                    lastStep = new MacroExecutionEventArgs
                    {
                        RootMacroId = root.Id,
                        MacroName = MacroExecutionPlan.DisplayName(frame.Profile),
                        MacroPath = string.Join(" → ", stack.Select(item => MacroExecutionPlan.DisplayName(item.Profile))),
                        ActionIndex = CurrentActionIndex,
                        Action = action,
                        Outcome = MacroStepOutcome.Started
                    };
                    ActionStarted?.Invoke(this, lastStep);
                    await WaitForResumeAsync(cancellationToken);
                    if (action is ExecuteMacroAction transfer)
                    {
                        var target = plan.GetTarget(transfer);
                        if (transfer.Mode == MacroTransferMode.Call)
                        {
                            if (stack.Count >= MaxCallDepth)
                            {
                                var depthDetail = strings.Format("ExecutorCallDepthExceeded", MaxCallDepth);
                                if (SkipFailedSteps)
                                {
                                    lastStep = lastStep.WithResult(MacroStepOutcome.Skipped,
                                        strings.Format("ExecutorStepSkippedDetail", depthDetail));
                                    OnActionExecuted(lastStep);
                                    StepSkipped?.Invoke(this, strings.Format("ExecutorStepSkipped", lastStep.ActionIndex + 1, depthDetail));
                                    continue;
                                }
                                return lastStep.WithResult(MacroStepOutcome.Failed, depthDetail);
                            }

                            frame.StartedCall = lastStep;
                            stack.Add(new ExecutionFrame(target));
                            continue;
                        }

                        stack.Clear();
                        stack.Add(new ExecutionFrame(target));
                        _rootProfile = _currentProfile = root = target;
                        CompletedLoopCount = 0;
                        CurrentActionIndex = 0;
                        earlyEnd = null;
                        lastStep = lastStep.WithResult(MacroStepOutcome.Completed, transfer.GetDescription(), rootMacroId: target.Id);
                        OnActionExecuted(lastStep);
                        // Yield between jumps even for two macros consisting only of a jump.
                        await Task.Delay(10, cancellationToken);
                        continue;
                    }

                    if (action is LoopBlockAction loop)
                    {
                        var (loopStep, movesOn) = ExecuteLoopMarker(loop, frame, lastStep, strings);
                        lastStep = loopStep;
                        OnActionExecuted(lastStep);
                        if (movesOn)
                            continue;

                        // 未跑满次数：等待间隔后回到本轮循环的第一步，期间仍可暂停或停止。
                        var state = frame.Loops[^1];
                        if (state.IntervalMs > 0)
                            await Task.Delay(state.IntervalMs, cancellationToken);
                        frame.NextStep = state.StartIndex + 1;
                        continue;
                    }

                    var result = await ExecuteActionAsync(action, frame.Positions, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    // 开启「出错不停止」后，检测到多个窗口符合绑定条件：关闭所有符合条件的
                    // 绑定窗口，并让宏从第一步重新开始运行（而不是跳过后继续下一步）。
                    if (!result.Success && SkipFailedSteps &&
                        result.MatchResult?.ScopeFailureKey == "ImageScopeMultipleWindows")
                    {
                        var closed = 0;
                        var scope = action switch
                        {
                            FindImageAction image => image.SearchScope,
                            FindColorAction color => color.SearchScope,
                            _ => null
                        };
                        if (scope != null)
                            closed = await _closeMatchingWindows(scope, cancellationToken);
                        cancellationToken.ThrowIfCancellationRequested();
                        lastStep = lastStep.WithResult(MacroStepOutcome.Skipped,
                            strings.Format("ExecutorMultipleWindowsRestartDetail", closed), result.MatchResult);
                        OnActionExecuted(lastStep);
                        MacroRestarting?.Invoke(this,
                            strings.Format("ExecutorMultipleWindowsRestarting", closed));
                        throw new RestartMacroException();
                    }
                    var outcome = result.Success ? MacroStepOutcome.Completed : MacroStepOutcome.Failed;
                    var detail = result.Message;
                    // 绑定的窗口还没打开时，这一步没有可搜索的区域。这是运行时的状态，
                    // 不是配置错误，也不该让整个宏停下：按“跳过”处理，继续后面的步骤。
                    var scopeWindowMissing = result.MatchResult?.ScopeFailureKey == "ImageScopeWindowMissing";
                    if (!result.Success && (result.MatchResult?.IsOrdinaryMiss == true || scopeWindowMissing))
                    {
                        var behavior = action switch
                        {
                            FindImageAction image => image.NotFoundBehavior,
                            FindColorAction color => color.NotFoundBehavior,
                            _ => ImageNotFoundBehavior.Stop
                        };
                        if (behavior == ImageNotFoundBehavior.Stop && scopeWindowMissing)
                            behavior = ImageNotFoundBehavior.SkipStep;
                        if (behavior == ImageNotFoundBehavior.SkipStep)
                        {
                            outcome = MacroStepOutcome.Skipped;
                            detail = scopeWindowMissing
                                ? strings.GetString("ExecutorImageWindowSkipped")
                                : strings.GetString(action is FindColorAction ? "ExecutorColorSkipped" : "ExecutorImageSkipped");
                        }
                        else if (behavior == ImageNotFoundBehavior.EndRound)
                        {
                            outcome = MacroStepOutcome.RoundEnded;
                            detail = strings.GetString(action is FindColorAction ? "ExecutorColorRoundEnded" : "ExecutorRoundEnded");
                        }
                        else if (behavior == ImageNotFoundBehavior.EndCall)
                        {
                            // 只有处在被调用的宏里才有“本次调用”可结束；主脚本里退化为结束本轮。
                            if (stack.Count > 1)
                            {
                                outcome = MacroStepOutcome.CallEnded;
                                detail = strings.GetString(action is FindColorAction ? "ExecutorColorCallEnded" : "ExecutorImageCallEnded");
                            }
                            else
                            {
                                outcome = MacroStepOutcome.RoundEnded;
                                detail = strings.GetString(action is FindColorAction ? "ExecutorColorRoundEnded" : "ExecutorRoundEnded");
                            }
                        }
                    }
                    lastStep = lastStep.WithResult(outcome, detail, result.MatchResult);
                    if (outcome == MacroStepOutcome.Failed && SkipFailedSteps)
                    {
                        // 开关开启后，任何原本会让宏停止的步骤失败都改为跳过本步，继续下一步。
                        lastStep = lastStep.WithResult(MacroStepOutcome.Skipped,
                            strings.Format("ExecutorStepSkippedDetail", detail), result.MatchResult);
                        StepSkipped?.Invoke(this, strings.Format("ExecutorStepSkipped", lastStep.ActionIndex + 1, detail));
                    }
                    OnActionExecuted(lastStep);
                    if (lastStep.Outcome == MacroStepOutcome.Failed)
                    {
                        var message = strings.Format("ExecutorStepFailed", lastStep.ActionIndex + 1, detail);
                        return lastStep.WithResult(lastStep.Outcome, strings.Format("MacroExecutionContext", lastStep.MacroPath, message),
                            recoverable: result.Recoverable);
                    }
                    if (outcome == MacroStepOutcome.CallEnded)
                    {
                        // 丢弃被结束的调用帧，回到调用处继续执行调用步骤之后的动作。
                        var finished = stack[^1];
                        stack.RemoveAt(stack.Count - 1);
                        var caller = stack[^1];
                        _currentProfile = caller.Profile;
                        CurrentActionIndex = caller.NextStep - 1;
                        lastStep = caller.StartedCall!.WithResult(MacroStepOutcome.Completed,
                            strings.Format("ExecutorCallEndedReturned", MacroExecutionPlan.DisplayName(finished.Profile)));
                        caller.StartedCall = null;
                        OnActionExecuted(lastStep);
                        continue;
                    }
                    if (outcome == MacroStepOutcome.RoundEnded)
                    {
                        earlyEnd = lastStep;
                        stack.RemoveRange(1, stack.Count - 1);
                        stack[0].StartedCall = null;
                        stack[0].Loops.Clear();
                        stack[0].NextStep = root.Actions.Count;
                    }
                }
            }
            catch (RestartMacroException) { throw; }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return lastStep.WithResult(MacroStepOutcome.Failed, strings.GetString("ExecutorCancelled"));
            }
            catch (Exception ex)
            {
                var message = strings.Format("ExecutorStepFailed", lastStep.ActionIndex + 1,
                    strings.Format("ExecutorError", ex.Message));
                return lastStep.WithResult(MacroStepOutcome.Failed,
                    strings.Format("MacroExecutionContext", lastStep.MacroPath, message), recoverable: true);
            }
        }

        private sealed class ExecutionFrame(MacroProfile profile)
        {
            public MacroProfile Profile { get; } = profile;
            public int NextStep { get; set; }
            public MacroExecutionEventArgs? StartedCall { get; set; }
            public Dictionary<string, Point> Positions { get; } = new(StringComparer.Ordinal);

            /// <summary>当前正在执行的循环块，最后一个是最内层。</summary>
            public List<LoopState> Loops { get; } = new();
        }

        /// <summary>内部控制流：中止当前会话，由 ExecuteAsync 从根宏第一步重新开始。</summary>
        private sealed class RestartMacroException : Exception;

        /// <summary>一个正在执行的循环块。</summary>
        private sealed class LoopState(int startIndex, int loopCount, int intervalMs)
        {
            /// <summary>「循环开始」步骤的下标。</summary>
            public int StartIndex { get; } = startIndex;
            public int LoopCount { get; } = loopCount;
            public int IntervalMs { get; } = intervalMs;
            /// <summary>已经完整跑过的轮数。</summary>
            public int Iterations { get; set; }
        }

        /// <summary>
        /// 处理循环块标记。返回的 movesOn 为 false 表示需要重新执行本轮的步骤。
        /// </summary>
        private static (MacroExecutionEventArgs Step, bool MovesOn) ExecuteLoopMarker(
            LoopBlockAction loop, ExecutionFrame frame, MacroExecutionEventArgs step, LocalizationService strings)
        {
            if (loop.Part == LoopPart.Start)
            {
                frame.Loops.Add(new LoopState(step.ActionIndex, loop.LoopCount, loop.IntervalMs));
                var count = loop.LoopCount <= 0
                    ? strings.GetString("MacroUnlimitedRuns")
                    : strings.Format("LoopCountText", loop.LoopCount);
                return (step.WithResult(MacroStepOutcome.Completed,
                    strings.Format("ExecutorLoopStarted", count, loop.IntervalMs)), true);
            }

            // 结构在预检时已校验配对，这里只做防御。
            if (frame.Loops.Count == 0)
                return (step.WithResult(MacroStepOutcome.Completed, loop.GetDescription()), true);

            var state = frame.Loops[^1];
            state.Iterations++;
            if (state.LoopCount > 0 && state.Iterations >= state.LoopCount)
            {
                frame.Loops.RemoveAt(frame.Loops.Count - 1);
                return (step.WithResult(MacroStepOutcome.Completed,
                    strings.Format("ExecutorLoopFinished", state.Iterations)), true);
            }

            var total = state.LoopCount <= 0
                ? strings.GetString("MacroUnlimitedRuns")
                : state.LoopCount.ToString();
            return (step.WithResult(MacroStepOutcome.Completed,
                strings.Format("ExecutorLoopIteration", state.Iterations, total)), false);
        }

        private async Task WaitForResumeAsync(CancellationToken cancellationToken)
        {
            while (_isPaused)
                await Task.Delay(100, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
        }

        private void Finish(MacroExecutionEventArgs result, CancellationToken cancellationToken)
        {
            MacroExecutionState finalState;
            bool cancelled;
            lock (_lockObject)
            {
                // Order the final transition with Stop/Pause. A stop accepted while
                // the last step finishes must still report a cancelled session.
                cancelled = cancellationToken.IsCancellationRequested;
                finalState = result.Success && !cancelled ? MacroExecutionState.Completed : MacroExecutionState.Stopped;
                State = finalState;
                _isPaused = false;
            }
            if (cancelled)
                result = result.WithResult(MacroStepOutcome.Failed, LocalizationService.Current.GetString("ExecutorCancelled"));
            StateChanged?.Invoke(this, finalState);
            OnExecutionCompleted(result);
        }

        /// <summary>
        /// 执行单个动作。最后一个返回值表示失败是否可能在重跑后恢复（只在失败时有意义）。
        /// </summary>
        private async Task<(bool Success, string Message, MatchResult? MatchResult, bool Recoverable)> ExecuteActionAsync(
            MacroAction action, Dictionary<string, Point> positions, CancellationToken cancellationToken)
        {
            try
            {
                switch (action)
                {
                    case FindImageAction findImageAction:
                        return await ExecuteFindImageActionAsync(findImageAction, cancellationToken);

                    case FindColorAction findColorAction:
                        return await ExecuteFindColorActionAsync(findColorAction, positions, cancellationToken);

                    case WaitAction waitAction:
                        return await ExecuteWaitActionAsync(waitAction, cancellationToken);

                    case MouseClickAction mouseClickAction:
                        return await ExecuteMouseClickActionAsync(mouseClickAction, positions, cancellationToken);

                    case MouseScrollAction mouseScrollAction:
                        await _inputService.ScrollAsync(mouseScrollAction, cancellationToken);
                        return (true, mouseScrollAction.GetDescription(), null, false);

                    case KeyPressAction keyPressAction:
                        await _inputService.PressKeyAsync(keyPressAction, cancellationToken);
                        return (true, keyPressAction.GetDescription(), null, false);

                    default:
                        return (false, LocalizationService.Current.Format("ActionUnknownType", action.Type), null, false);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 点击被系统拒绝、窗口在操作前移动等都属运行时状态，重跑可能恢复。
                return (false, LocalizationService.Current.Format("ExecutorActionError", ex.Message), null, true);
            }
        }

        /// <summary>
        /// 执行找图动作
        /// </summary>
        private async Task<(bool Success, string Message, MatchResult? MatchResult, bool Recoverable)> ExecuteFindImageActionAsync(FindImageAction action, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(action.ImagePath))
            {
                return (false, LocalizationService.Current.GetString("ExecutorEmptyImagePath"), null, false);
            }

            action = action.Clone();
            var matchResult = await _imageMatchService.WaitForImageAsync(
                action, cancellationToken, FindImageTimeoutMs, FindImageIntervalMs,
                // 默认按识别到的坐标直接执行；只有动作显式要求时才在点击前重新截图核对。
                verifyBeforeReturn: action.VerifyBeforeClick);

            // FindImage 是同步 CPU 操作，停止请求可能发生在匹配过程中。
            // 匹配返回后必须再次检查，绝不能在已停止的情况下操作鼠标。
            cancellationToken.ThrowIfCancellationRequested();

            if (!matchResult.Found)
            {
                var reason = string.IsNullOrWhiteSpace(matchResult.ErrorMessage)
                    ? LocalizationService.Current.GetMatchFailureText(matchResult.FailureReason)
                    : matchResult.ErrorMessage;
                return (false, LocalizationService.Current.Format("ExecutorImageNotFound", reason, matchResult.Similarity),
                    matchResult, IsRecoverableMatchFailure(matchResult));
            }

            return await ExecuteMatchedPointActionAsync(action.Operation, matchResult, cancellationToken);
        }

        /// <summary>
        /// 诊断标记：模板本身无效、范围配置错误标记为不可恢复，其余失败视为瞬时问题。
        /// 仅用于诊断：步骤失败后是否跳过由 SkipFailedSteps 决定，不代表自动重跑。
        /// </summary>
        private static bool IsRecoverableMatchFailure(MatchResult result)
        {
            if (result.FailureReason is MatchFailureReason.InvalidTemplate or MatchFailureReason.UninformativeTemplate)
                return false;
            return result.ScopeFailureKey is not ("ImageScopeSelectWindow" or "ImageScopeInvalidRegion");
        }

        private async Task<(bool Success, string Message, MatchResult? MatchResult, bool Recoverable)> ExecuteFindColorActionAsync(
            FindColorAction action, Dictionary<string, Point> positions, CancellationToken cancellationToken)
        {
            var strings = LocalizationService.Current;
            var save = action.Operation == ColorOperation.SavePosition;
            // A later failed search for the same variable must invalidate its previous point.
            var name = save ? action.VariableName.Trim() : string.Empty;
            if (save) positions.Remove(name);

            var result = await _colorSearchService.WaitForColorAsync(action, cancellationToken, verifyBeforeReturn: !save);
            cancellationToken.ThrowIfCancellationRequested();
            if (!result.Found)
            {
                var message = result.IsOrdinaryMiss ? strings.Format("ExecutorColorNotFound", action.TargetColor)
                    : string.IsNullOrWhiteSpace(result.ErrorMessage) ? strings.GetMatchFailureText(result.FailureReason)
                    : result.ErrorMessage;
                return (false, message, result, IsRecoverableMatchFailure(result));
            }
            if (save)
            {
                positions[name] = new Point(result.ClickX, result.ClickY);
                return (true, strings.Format("ExecutorPositionSaved", name, result.ClickX, result.ClickY), result, false);
            }
            return await ExecuteMatchedPointActionAsync(action.Operation.ToString(), result, cancellationToken);
        }

        private async Task<(bool Success, string Message, MatchResult? MatchResult, bool Recoverable)> ExecuteMatchedPointActionAsync(
            string operation, MatchResult matchResult, CancellationToken cancellationToken)
        {
            var clickX = matchResult.ClickX;
            var clickY = matchResult.ClickY;

            cancellationToken.ThrowIfCancellationRequested();

            switch (operation.ToLowerInvariant())
            {
                case "click":
                    cancellationToken.ThrowIfCancellationRequested();
                    await _inputService.ClickAsync(clickX, clickY, false, cancellationToken);
                    await Task.Delay(50, cancellationToken); // 短暂延迟确保点击生效
                    return (true, LocalizationService.Current.Format("ExecutorClicked", clickX, clickY), matchResult, false);

                case "rightclick":
                    cancellationToken.ThrowIfCancellationRequested();
                    await _inputService.ClickAsync(clickX, clickY, true, cancellationToken);
                    await Task.Delay(50, cancellationToken);
                    return (true, LocalizationService.Current.Format("ExecutorRightClicked", clickX, clickY), matchResult, false);

                case "moveto":
                    _inputService.MoveTo(clickX, clickY, cancellationToken);
                    return (true, LocalizationService.Current.Format("ExecutorMovedTo", clickX, clickY), matchResult, false);

                default:
                    return (false, LocalizationService.Current.Format("ExecutorUnknownOperation", operation), matchResult, false);
            }
        }

        /// <summary>
        /// 执行等待动作
        /// </summary>
        private async Task<(bool Success, string Message, MatchResult? MatchResult, bool Recoverable)> ExecuteWaitActionAsync(WaitAction action, CancellationToken cancellationToken)
        {
            if (action.WaitSeconds <= 0)
            {
                return (true, LocalizationService.Current.GetString("ExecutorZeroWait"), null, false);
            }

            await Task.Delay((int)(action.WaitSeconds * 1000), cancellationToken);
            return (true, LocalizationService.Current.Format("ExecutorWaited", action.WaitSeconds), null, false);
        }

        /// <summary>
        /// 执行鼠标点击位置动作
        /// </summary>
        private async Task<(bool Success, string Message, MatchResult? MatchResult, bool Recoverable)> ExecuteMouseClickActionAsync(
            MouseClickAction action, Dictionary<string, Point> positions, CancellationToken cancellationToken)
        {
            int x = action.X;
            int y = action.Y;
            if (action.PositionSource == ClickPositionSource.Variable)
            {
                if (!positions.TryGetValue(action.VariableName.Trim(), out var point))
                    return (false, LocalizationService.Current.Format("ExecutorPositionMissing", action.VariableName), null, true);
                x = point.X;
                y = point.Y;
            }

            cancellationToken.ThrowIfCancellationRequested();

            switch (action.Operation.ToLower())
            {
                case "click":
                    cancellationToken.ThrowIfCancellationRequested();
                    await _inputService.ClickAsync(x, y, false, cancellationToken);
                    await Task.Delay(50, cancellationToken);
                    return (true, LocalizationService.Current.Format("ExecutorClicked", x, y), null, false);

                case "rightclick":
                    cancellationToken.ThrowIfCancellationRequested();
                    await _inputService.ClickAsync(x, y, true, cancellationToken);
                    await Task.Delay(50, cancellationToken);
                    return (true, LocalizationService.Current.Format("ExecutorRightClicked", x, y), null, false);

                default:
                    return (false, LocalizationService.Current.Format("ExecutorUnknownOperation", action.Operation), null, false);
            }
        }

        /// <summary>
        /// 设置执行状态
        /// </summary>
        private void SetState(MacroExecutionState newState)
        {
            if (State != newState)
            {
                State = newState;
                StateChanged?.Invoke(this, newState);
                System.Diagnostics.Debug.WriteLine($"宏执行状态变更: {newState}");
            }
        }

        /// <summary>
        /// 触发动作执行完成事件
        /// </summary>
        protected virtual void OnActionExecuted(MacroExecutionEventArgs e)
        {
            ActionExecuted?.Invoke(this, e);
        }

        /// <summary>
        /// 触发宏执行完成事件
        /// </summary>
        protected virtual void OnExecutionCompleted(MacroExecutionEventArgs e)
        {
            ExecutionCompleted?.Invoke(this, e);
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            lock (_lockObject)
            {
                if (_disposed)
                    return;

                _disposed = true;
            }

            Stop();

            // 清理事件订阅
            ActionStarted = null;
            ActionExecuted = null;
            ExecutionCompleted = null;
            StateChanged = null;
            StepSkipped = null;
            MacroRestarting = null;

            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
        }
    }
}
