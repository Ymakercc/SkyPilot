namespace SkyPilot;

internal enum Phase { Idle, Waiting, Paused, Done, Stopped, Lost, Error }
internal record Target(nint Handle, uint Pid, string Title);

// All state transitions and the final delivery run on the WPF dispatcher.
// Calling Cancel alone is insufficient: a remote response can arrive afterwards.
internal sealed class Session(Func<CancellationToken, Task<string>> request, Func<Target,bool> isValid)
{
    private long version;
    private CancellationTokenSource? pending;
    internal Target? Scope { get; private set; }
    internal Phase State { get; private set; }
    internal string Preview { get; private set; } = "";
    internal int Discarded { get; private set; }
    internal bool Active => State is Phase.Waiting or Phase.Paused;
    internal event Action? Changed;

    internal void Reset()
    {
        if (Active) return;
        ++version;
        Discarded = 0;
        Preview = "";
        State = Phase.Idle;
        Changed?.Invoke();
    }

    internal Task Start(Target target)
    {
        if (Active) return Task.CompletedTask;
        Scope = target;
        Preview = "";
        Discarded = 0;
        return Run();
    }

    internal void Pause()
    {
        if (State == Phase.Waiting) Invalidate(Phase.Paused);
    }

    internal Task Resume() => State == Phase.Paused ? Run() : Task.CompletedTask;
    internal void Stop()
    {
        if (Active) Invalidate(Phase.Stopped);
    }

    internal void Validate()
    {
        if (Active && (Scope is null || !isValid(Scope))) Invalidate(Phase.Lost);
    }

    private void Invalidate(Phase next)
    {
        ++version;
        var old = pending;
        pending = null;
        State = next;
        if (next != Phase.Paused) Scope = null;
        old?.Cancel();
        Changed?.Invoke();
    }

    private async Task Run()
    {
        if (Scope is null || !isValid(Scope)) { Invalidate(Phase.Lost); return; }
        using var cts = new CancellationTokenSource();
        pending = cts;
        long current = ++version;
        State = Phase.Waiting;
        Changed?.Invoke();
        try
        {
            string output = await request(cts.Token);
            if (current != version || cts.IsCancellationRequested)
            {
                ++Discarded;
                Changed?.Invoke();
                return;
            }
            if (Scope is null || !isValid(Scope)) { Invalidate(Phase.Lost); return; }
            Preview = output;
            pending = null;
            Scope = null;
            State = Phase.Done;
            Changed?.Invoke();
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        catch (Exception) { if (current == version) Invalidate(Phase.Error); }
    }
}

internal static class Demo
{
    internal static async Task<string> Reply(CancellationToken token)
    {
        // Simulate a server that has already sent a response when cancellation arrives.
        await Task.Delay(4000, CancellationToken.None);
        return "建议先定位“设置”按钮，再检查它是否可见。";
    }
}
