using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Bunit;

namespace Klyroo.Spreadsheet.Tests;

// Time checks of the tests. They must catch a step that became quadratic, not fail because the machine is busy:
// - Growth compares the same work at two sizes, in the processor time of the test thread (time spent waiting for a processor
//   does not count), alternating the sizes and keeping the best of a few runs: four times the rows costs about four times
//   the time when the work is linear, sixteen times when it is quadratic;
// - the absolute bounds only catch a hung import, so they are loose, and KLYROO_TEST_TIME_SCALE multiplies them
//   (for instance 4 on a shared CI agent), along with the wait of the bUnit tests.
internal static class TimeBudget
{
    public const string ScaleVariable = "KLYROO_TEST_TIME_SCALE";

    // Four times the input may cost up to this many times the time before a step counts as worse than linear.
    public const double MaxLinearGrowth = 9;

    public static double Factor { get; } = ReadFactor(Environment.GetEnvironmentVariable(ScaleVariable));

    public static double ReadFactor(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var factor) && factor > 1 ? factor : 1;

    public static TimeSpan Of(TimeSpan bound) => bound * Factor;

    // How many times longer the work takes for factor x size than for size.
    public static double Growth(Action<int> work, int size, int factor = 4, int runs = 5) =>
        Growth(n => () => work(n), size, factor, runs);

    // The same, when the work needs a setup that is not timed: prepare(n) sets it up and returns the work to time, which runs several times.
    public static double Growth(Func<int, Action> prepare, int size, int factor = 4, int runs = 5)
    {
        var small = prepare(size);
        var large = prepare(size * factor);
        small();                                            // warm-up: compiles the code paths
        var smallTime = TimeSpan.MaxValue;
        var largeTime = TimeSpan.MaxValue;
        for (var i = 0; i < runs; i++)
        {
            smallTime = Min(smallTime, Measure(small));
            largeTime = Min(largeTime, Measure(large));
        }
        return largeTime.Ticks / (double)Math.Max(smallTime.Ticks, 1);
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static TimeSpan Measure(Action work)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var noGc = false;
        try
        {
            noGc = GC.TryStartNoGCRegion(64 * 1024 * 1024);
        }
        catch (InvalidOperationException)
        {
            // another test holds a no-GC region: measure with collections
        }
        try
        {
            var start = ThreadTime();
            work();
            return ThreadTime() - start;
        }
        finally
        {
            if (noGc && GCSettings.LatencyMode == GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
        }
    }

    // Processor time of the calling thread; wall-clock time where the platform has no such clock.
    private static TimeSpan ThreadTime()
    {
        if (OperatingSystem.IsLinux() && ClockGetTime(3, out var linux) == 0) return FromTimespec(linux);      // CLOCK_THREAD_CPUTIME_ID
        if (OperatingSystem.IsMacOS() && ClockGetTime(16, out var mac) == 0) return FromTimespec(mac);
        if (OperatingSystem.IsWindows() && GetThreadTimes(GetCurrentThread(), out _, out _, out var kernel, out var user)) return TimeSpan.FromTicks(kernel + user);
        return Stopwatch.GetElapsedTime(0);
    }

    private static TimeSpan FromTimespec(Timespec time) => TimeSpan.FromTicks(time.Seconds * TimeSpan.TicksPerSecond + time.Nanoseconds / 100);

    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec
    {
        public long Seconds;
        public long Nanoseconds;
    }

    [DllImport("libc", EntryPoint = "clock_gettime")]
    private static extern int ClockGetTime(int clock, out Timespec time);

    [DllImport("kernel32")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);

    // bUnit waits 1 s by default in WaitForAssertion: a busy machine can take longer to run a render. A wait that passes returns at once.
    [ModuleInitializer]
    internal static void WaitLonger() => BunitContext.DefaultWaitTimeout = Of(TimeSpan.FromSeconds(10));
}
