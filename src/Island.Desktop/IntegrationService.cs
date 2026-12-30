using System.Windows.Threading;
using Island.Core.Agents;
using Island.Core.Protocol;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Windows.Ipc;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Runs the local receivers only while a source that needs them is enabled. Dispatcher-owned.</summary>
internal sealed class IntegrationService(TaskHub hub, Dispatcher dispatcher, string endpointPrefix = "") : IDisposable
{
    private volatile IntegrationSettings _enabled = new();
    private LocalReceiver? _status;
    private LocalReceiver? _agents;
    private DateTimeOffset? _lastClaude;
    private volatile int _period; // Changes whenever Claude Code is switched on or off.

    /// <summary>A source is enabled but its receiver could not start.</summary>
    public bool HasProblem { get; private set; }

    /// <summary>
    /// Plain evidence of a working connection. Hook files are not inspected: Claude Code may use a
    /// settings folder that Island cannot know about.
    /// </summary>
    public string ClaudeStatus =>
        !_enabled.ClaudeCode ? "Claude Code: off."
        : _agents is null ? "Claude Code: not available, because the local receiver did not start."
        : _lastClaude is { } time ? $"Claude Code: on. Last status received at {time.ToLocalTime():t}."
        : "Claude Code: on, but nothing received yet. Run island claude to check its hooks.";

    /// <summary>Raised on the dispatcher when <see cref="ClaudeStatus"/> may have changed.</summary>
    public event Action? Received;

    public void Apply(IntegrationSettings enabled)
    {
        if (_enabled.ClaudeCode != enabled.ClaudeCode)
        {
            _period++;
            _lastClaude = null; // An earlier period says nothing about this one.
        }

        _enabled = enabled;
        bool agents = enabled.Codex || enabled.ClaudeCode;
        HasProblem = !Set(ref _status, enabled.BuildCli || agents, "Status", OnStatusAsync)
            | !Set(ref _agents, agents, "Agent", OnAgentAsync);
    }

    public void Dispose() => Apply(new IntegrationSettings());

    private bool Set(ref LocalReceiver? receiver, bool wanted, string endpoint, LocalReceiver.Handler handler)
    {
        if (!wanted)
        {
            receiver?.Dispose();
            receiver = null;
            return true;
        }

        receiver ??= LocalReceiver.TryStart(endpointPrefix + endpoint, handler);
        return receiver is not null;
    }

    private async Task<byte[]> OnStatusAsync(ReadOnlyMemory<byte> payload, uint process, CancellationToken token)
    {
        StatusRequest request = StatusProtocol.ReadRequest(payload);
        StatusResult result = request.Error ?? await ReportAsync(request.Report!, process, token).ConfigureAwait(false);
        return StatusProtocol.WriteReply(new StatusReply(request.EventId, result));
    }

    private async Task<StatusResult> ReportAsync(TaskReport report, uint process, CancellationToken token)
    {
        if (!IsEnabled(report.Source))
        {
            return StatusResult.Disabled;
        }

        // Progress is frequent and the window is already known from the start of the run.
        SourceWindow? source = report.Progress is null ? SourceWindow.FindForProcess(process) : null;
        return await OnDispatcherAsync(() => IsEnabled(report.Source)
            ? hub.Report(report, source) switch
            {
                ReduceResult.Accepted => StatusResult.Accepted,
                ReduceResult.Duplicate => StatusResult.Duplicate,
                ReduceResult.Ignored => StatusResult.Ignored,
                ReduceResult.Busy => StatusResult.Busy,
                _ => StatusResult.Invalid,
            }
            : StatusResult.Disabled, token).ConfigureAwait(false);
    }

    private async Task<byte[]> OnAgentAsync(ReadOnlyMemory<byte> payload, uint process, CancellationToken token)
    {
        StatusResult result = StatusResult.Invalid;
        int period = _period;
        if (AgentProtocol.Read(payload) is { } signal)
        {
            SourceWindow? source = signal.Event is AgentEvent.Resumed or AgentEvent.SessionEnded || !IsEnabled(signal.Provider)
                ? null
                : SourceWindow.FindForProcess(process);
            result = await OnDispatcherAsync(() =>
            {
                if (!IsEnabled(signal.Provider) || period != _period)
                {
                    return StatusResult.Disabled;
                }

                if (signal.Provider == TaskSource.ClaudeCode)
                {
                    _lastClaude = DateTimeOffset.Now;
                    Received?.Invoke();
                }

                return hub.Report(signal, source) ? StatusResult.Accepted : StatusResult.Busy;
            }, token).ConfigureAwait(false);
        }

        return StatusProtocol.WriteReply(new StatusReply(null, result));
    }

    private async Task<StatusResult> OnDispatcherAsync(Func<StatusResult> action, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(LocalReceiver.Deadline / 2);
        try
        {
            return await dispatcher.InvokeAsync(action, DispatcherPriority.Normal, limit.Token);
        }
        catch (OperationCanceledException)
        {
            return StatusResult.Busy; // Cancelled before it ran, so a retry is safe.
        }
    }

    private bool IsEnabled(TaskSource source) => source switch
    {
        TaskSource.BuildCli => _enabled.BuildCli,
        TaskSource.Codex => _enabled.Codex,
        TaskSource.ClaudeCode => _enabled.ClaudeCode,
        _ => false,
    };
}
