using System.Diagnostics;

namespace ChaosLab.ChaosAgent;

/// <summary>
/// Burns CPU on every core of the machine, like the CPU Pressure fault of the Chaos Studio agent.
/// Each thread is busy for <c>level</c> milliseconds out of every 100 milliseconds.
/// </summary>
public sealed class CpuPressure
{
    private const int WindowMilliseconds = 100;
    private readonly object _gate = new();
    private CancellationTokenSource? _stop;

    /// <summary>Target load per core in percent; 0 when not running.</summary>
    public int Level { get; private set; }

    /// <summary>
    /// Starts the pressure, replacing any pressure already running.
    /// </summary>
    /// <param name="level">Busy share of each 100 ms window, 1 to 99.</param>
    /// <param name="threadCount">Number of busy threads, usually the number of logical processors.</param>
    public void Start(int level, int threadCount)
    {
        lock (_gate)
        {
            StopCore();
            var stop = new CancellationTokenSource();
            for (var index = 0; index < threadCount; index++)
            {
                var thread = new Thread(() => Burn(level, stop.Token))
                {
                    IsBackground = true,
                    Name = $"cpu-pressure-{index}",
                };
                thread.Start();
            }

            _stop = stop;
            Level = level;
        }
    }

    /// <summary>
    /// Stops the pressure.
    /// </summary>
    public void Stop()
    {
        lock (_gate)
        {
            StopCore();
        }
    }

    private static void Burn(int level, CancellationToken cancellationToken)
    {
        var busy = TimeSpan.FromMilliseconds(level);
        var watch = new Stopwatch();
        while (!cancellationToken.IsCancellationRequested)
        {
            watch.Restart();
            while (watch.Elapsed < busy)
            {
                // Busy loop on purpose.
            }

            Thread.Sleep(WindowMilliseconds - level);
        }
    }

    private void StopCore()
    {
        _stop?.Cancel();
        _stop?.Dispose();
        _stop = null;
        Level = 0;
    }
}
