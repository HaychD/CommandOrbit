using System.Windows.Threading;

namespace CommandOrbit.Core;

internal static class IdleTrim
{
    private static DispatcherTimer? _timer;

    public static void Schedule()
    {
        if(_timer is null)
        {
            _timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(2) };
            _timer.Tick += (_, _) => Run();
        }

        _timer.Stop();
        _timer.Start();
    }

    private static void Run()
    {
        _timer!.Stop();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
