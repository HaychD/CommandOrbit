using System.Diagnostics;
using System.Windows.Threading;
using CommandOrbit.UI;

namespace CommandOrbit;

internal sealed class BootSteps(SplashWindow? splash)
{
    private static readonly TimeSpan MinStep = TimeSpan.FromMilliseconds(150);
    private long _started;

    public void Show() => splash?.Show();

    public async Task Begin(string text)
    {
        if(splash is null) return;

        _started = Stopwatch.GetTimestamp();
        splash.Begin(text);

        await Dispatcher.Yield(DispatcherPriority.Background);
    }

    public async Task Done(string? detail = null, bool warning = false)
    {
        if(splash is null) return;

        splash.Complete(detail, warning);
        var left = MinStep - Stopwatch.GetElapsedTime(_started);

        if(left > TimeSpan.Zero) await Task.Delay(left);
    }

    public Task FinishAsync() => splash?.FinishAsync() ?? Task.CompletedTask;

    public void Abort() => splash?.Close();
}
