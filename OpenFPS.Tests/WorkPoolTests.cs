using System.Collections.Concurrent;
using OpenFPS.Native.Platform;

namespace OpenFPS.Tests;

/// <summary>
/// The work pool alone (docs/BAKE_AND_SCHEDULE.md, stage 1, step 1): class order, the floor, trace leases, promotion
/// after age, late counts, steps, Manual mode, shutdown and a job that throws. Waits are on events with ten seconds
/// of room; nothing compares a sleep with a tight bound. Order is made certain by holding every worker in a gate job
/// while the rest is queued.
/// </summary>
public class WorkPoolTests
{
    private static readonly TimeSpan Room = TimeSpan.FromSeconds(10);

    /// <summary>A job that holds a worker until the test lets it go.</summary>
    private sealed class Gate
    {
        private readonly ManualResetEventSlim _in = new(false), _out = new(false);
        public Action Job => () => { _in.Set(); Assert.True(_out.Wait(Room)); };
        public void WaitIn() => Assert.True(_in.Wait(Room));
        public void Open() => _out.Set();
    }

    private static void Await(Func<bool> done)
    {
        var end = DateTime.UtcNow + Room;
        while (!done()) { Assert.True(DateTime.UtcNow < end, "timed out"); Thread.Sleep(2); }
    }

    private static WorkPoolOptions NoAge(int? floor = null, int? leases = null, Func<long>? clock = null) => new()
    {
        Floor = floor, TraceLeases = leases, TraceAge = TimeSpan.Zero, BuildAge = TimeSpan.Zero, Clock = clock,
    };

    [Fact]
    public void The_highest_class_goes_first()
    {
        var pool = new WorkPool(1, NoAge());
        var gate = new Gate();
        pool.Submit(JobClass.Build, gate.Job);
        gate.WaitIn();
        var order = new ConcurrentQueue<JobClass>();
        foreach (var c in new[] { JobClass.Build, JobClass.Trace, JobClass.Query, JobClass.Placement, JobClass.Mix })
        {
            var cls = c;
            pool.Submit(cls, () => order.Enqueue(cls));
        }
        gate.Open();
        Assert.True(pool.Stop());
        Assert.Equal(new[] { JobClass.Mix, JobClass.Placement, JobClass.Query, JobClass.Trace, JobClass.Build }, order.ToArray());
    }

    [Fact]
    public void The_earliest_deadline_goes_first_in_a_class()
    {
        long now = 1000;
        var pool = new WorkPool(1, NoAge(clock: () => now));
        var gate = new Gate();
        pool.Submit(JobClass.Mix, gate.Job);
        gate.WaitIn();
        var order = new ConcurrentQueue<int>();
        pool.Submit(JobClass.Mix, () => order.Enqueue(0));                 // none: after any deadline
        pool.Submit(JobClass.Mix, () => order.Enqueue(1), deadline: 5000);
        pool.Submit(JobClass.Mix, () => order.Enqueue(2), deadline: 3000);
        pool.Submit(JobClass.Mix, () => order.Enqueue(3), deadline: 3000); // ties in submission order
        gate.Open();
        Assert.True(pool.Stop());
        Assert.Equal(new[] { 2, 3, 1, 0 }, order.ToArray());
    }

    [Fact]
    public void The_floor_never_takes_a_trace_or_a_build()
    {
        var pool = new WorkPool(4, NoAge(floor: 3));   // WorkPool.0-2 are the floor, WorkPool.3 serves everything
        var names = new ConcurrentBag<string>();
        for (int i = 0; i < 40; i++)
        {
            pool.Submit(JobClass.Trace, () => names.Add(Thread.CurrentThread.Name!));
            pool.Submit(JobClass.Build, () => names.Add(Thread.CurrentThread.Name!));
            pool.Submit(JobClass.Mix, () => { });
        }
        Assert.True(pool.Stop());
        Assert.Equal(80, names.Count);
        Assert.All(names, n => Assert.Equal("WorkPool.3", n));
    }

    [Fact]
    public void The_floor_does_serve_mix_and_placement()
    {
        var pool = new WorkPool(2, NoAge(floor: 1));
        var gate = new Gate();
        pool.Submit(JobClass.Build, gate.Job);          // holds the one worker off the floor
        gate.WaitIn();
        var ran = new ManualResetEventSlim(false);
        pool.Submit(JobClass.Placement, () => ran.Set());
        Assert.True(ran.Wait(Room));                    // done by the floor while the other is held
        gate.Open();
        Assert.True(pool.Stop());
    }

    [Fact]
    public void No_more_trace_jobs_run_at_once_than_there_are_leases()
    {
        var pool = new WorkPool(5, NoAge(floor: 1, leases: 2));   // four workers could take traces; two leases
        int now = 0, peak = 0;
        var two = new ManualResetEventSlim(false);
        for (int i = 0; i < 12; i++)
            pool.Submit(JobClass.Trace, () =>
            {
                int n = Interlocked.Increment(ref now);
                int p;
                while ((p = Volatile.Read(ref peak)) < n && Interlocked.CompareExchange(ref peak, n, p) != p) { }
                if (n >= 2) two.Set();
                two.Wait(Room);                          // holds until two are in at once, so two is reached
                Thread.Sleep(5);
                Interlocked.Decrement(ref now);
            });
        Assert.True(pool.Stop());
        Assert.Equal(2, peak);
        Assert.Equal(12, pool.Completed(JobClass.Trace));
    }

    [Fact]
    public void A_waiting_build_is_served_as_a_trace_after_its_age_limit()
    {
        foreach (bool ageing in new[] { true, false })
        {
            long now = 0;
            var pool = new WorkPool(2, new WorkPoolOptions
            {
                Floor = 1, TraceAge = TimeSpan.Zero, BuildAge = ageing ? TimeSpan.FromSeconds(10) : TimeSpan.Zero, Clock = () => Volatile.Read(ref now),
            });
            var gate = new Gate();
            pool.Submit(JobClass.Build, gate.Job);       // holds the one worker that serves a build
            gate.WaitIn();
            var order = new ConcurrentQueue<string>();
            pool.Submit(JobClass.Build, () => order.Enqueue("build"));
            Interlocked.Add(ref now, 11 * System.Diagnostics.Stopwatch.Frequency);
            pool.Submit(JobClass.Trace, () => order.Enqueue("trace"));
            gate.Open();
            Assert.True(pool.Stop());
            Assert.Equal(ageing ? new[] { "build", "trace" } : new[] { "trace", "build" }, order.ToArray());
        }
    }

    [Fact]
    public void A_waiting_trace_is_served_as_a_query_after_its_age_limit()
    {
        long now = 0;
        var pool = new WorkPool(1, new WorkPoolOptions { TraceAge = TimeSpan.FromSeconds(2), Clock = () => Volatile.Read(ref now) });
        var gate = new Gate();
        pool.Submit(JobClass.Build, gate.Job);
        gate.WaitIn();
        var order = new ConcurrentQueue<string>();
        pool.Submit(JobClass.Trace, () => order.Enqueue("trace"));
        Interlocked.Add(ref now, 3 * System.Diagnostics.Stopwatch.Frequency);
        pool.Submit(JobClass.Query, () => order.Enqueue("query"));
        gate.Open();
        Assert.True(pool.Stop());
        // Served as a query, and first among them for having waited longest.
        Assert.Equal(new[] { "trace", "query" }, order.ToArray());
    }

    [Fact]
    public void A_job_finished_after_its_deadline_is_counted_late()
    {
        long now = 0;
        var pool = new WorkPool(2, NoAge(clock: () => Volatile.Read(ref now)));
        pool.Submit(JobClass.Mix, () => Interlocked.Add(ref now, 2000), deadline: 1000);  // ends at 2000: late
        pool.Submit(JobClass.Query, () => { }, deadline: long.MaxValue);                  // on time
        pool.Submit(JobClass.Query, () => Interlocked.Add(ref now, 1));                   // no deadline: never late
        Assert.True(pool.Stop());
        Assert.Equal(1, pool.Late(JobClass.Mix));
        Assert.Equal(0, pool.Late(JobClass.Query));
        Assert.Equal(2, pool.Completed(JobClass.Query));
    }

    [Fact]
    public void Pressure_is_the_deadline_work_against_the_workers()
    {
        var pool = new WorkPool(2, NoAge());
        Assert.Equal(0.0, pool.Pressure);
        var gate = new Gate();
        pool.Submit(JobClass.Mix, gate.Job, deadline: pool.After(TimeSpan.FromHours(1)));
        gate.WaitIn();
        Assert.Equal(0.5, pool.Pressure);
        pool.Submit(JobClass.Placement, () => { }, deadline: long.MaxValue);       // done at once by the other worker
        Await(() => pool.Pressure == 0.5 && pool.Completed(JobClass.Placement) == 1);
        gate.Open();
        Assert.True(pool.Stop());
        Assert.Equal(0.0, pool.Pressure);
    }

    [Fact]
    public void A_job_that_has_more_to_do_is_queued_again_behind_what_waits()
    {
        var pool = new WorkPool(1, NoAge());
        var gate = new Gate();
        pool.Submit(JobClass.Build, gate.Job);
        gate.WaitIn();
        var order = new ConcurrentQueue<string>();
        int step = 0;
        pool.SubmitSteps(JobClass.Query, () => { order.Enqueue("a" + ++step); return step < 3; });
        pool.Submit(JobClass.Query, () => order.Enqueue("b"));
        gate.Open();
        Assert.True(pool.Stop());
        Assert.Equal(new[] { "a1", "b", "a2", "a3" }, order.ToArray());
        Assert.Equal(2, pool.Completed(JobClass.Query));   // the steps are one job, b another
    }

    [Fact]
    public async Task Manual_runs_each_job_inline_in_submission_order()
    {
        var pool = new WorkPool(8, new WorkPoolOptions { Manual = true });
        var order = new List<string>();
        var caller = Thread.CurrentThread;
        pool.Submit(JobClass.Build, () => { Assert.Same(caller, Thread.CurrentThread); order.Add("build"); });
        pool.Submit(JobClass.Mix, () => order.Add("mix"));
        int n = 0;
        pool.SubmitSteps(JobClass.Trace, () => { order.Add("t" + ++n); return n < 2; });
        var task = pool.Run(JobClass.Query, () => { order.Add("run"); return 7; });
        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(7, await task);
        Assert.Equal(new[] { "build", "mix", "t1", "t2", "run" }, order);
        Assert.True(pool.Manual);
        Assert.True(pool.Stop());
        Assert.False(pool.Submit(JobClass.Mix, () => order.Add("late")));
        Assert.Equal(5, order.Count);
    }

    [Fact]
    public void Stop_drains_the_queue_and_then_refuses_work()
    {
        var pool = new WorkPool(2, NoAge());
        int ran = 0;
        for (int i = 0; i < 100; i++) pool.Submit((JobClass)(i % 5), () => Interlocked.Increment(ref ran));
        Assert.True(pool.Stop(drain: true));
        Assert.Equal(100, ran);
        Assert.False(pool.Submit(JobClass.Mix, () => Interlocked.Increment(ref ran)));
        Assert.Equal(1, pool.Dropped(JobClass.Mix));
        Assert.True(pool.Run(JobClass.Build, () => 1).IsCanceled);
        Assert.Equal(100, ran);
    }

    [Fact]
    public async Task Stop_without_draining_drops_what_is_queued_and_lets_running_jobs_finish()
    {
        var pool = new WorkPool(1, NoAge());
        var gate = new Gate();
        pool.Submit(JobClass.Build, gate.Job);
        gate.WaitIn();
        int ran = 0;
        for (int i = 0; i < 3; i++) pool.Submit(JobClass.Build, () => Interlocked.Increment(ref ran));
        var stopped = Task.Run(() => pool.Stop(drain: false));
        Await(() => pool.Dropped(JobClass.Build) == 3);
        gate.Open();
        Assert.True(await await Task.WhenAny(stopped, Task.Delay(Room).ContinueWith(_ => false)));
        Assert.Equal(0, ran);
    }

    [Fact]
    public void An_exception_in_a_job_does_not_kill_its_worker()
    {
        var pool = new WorkPool(1, NoAge());
        pool.Submit(JobClass.Build, () => throw new InvalidOperationException("on purpose"));
        pool.SubmitSteps(JobClass.Build, () => throw new InvalidOperationException("on purpose, in a step"));
        var task = pool.Run<int>(JobClass.Build, () => throw new InvalidOperationException("for the caller"));
        int after = 0;
        pool.Submit(JobClass.Build, () => after = 1);
        Assert.True(pool.Stop());
        Assert.Equal(1, after);
        Assert.Equal(2, pool.Failed);
        Assert.True(task.IsFaulted);
    }

    /// <summary>The same units give the same sum at any worker count: each writes its own slot, the sum is in unit order.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public void A_job_set_cut_by_unit_sums_the_same_at_any_worker_count(int workers)
    {
        static double Sum(int workers)
        {
            var pool = new WorkPool(workers, NoAge());
            var slot = new double[500];
            for (int u = 0; u < slot.Length; u++)
            {
                int unit = u;
                pool.Submit((JobClass)(unit % 5), () =>
                {
                    double x = 0;
                    for (int k = 1; k <= 200; k++) x += Math.Sin(unit * 0.001 + k) / k;
                    slot[unit] = x;
                });
            }
            Assert.True(pool.Stop());
            double sum = 0;
            for (int u = 0; u < slot.Length; u++) sum += slot[u];
            return sum;
        }
        Assert.Equal(BitConverter.DoubleToInt64Bits(Sum(1)), BitConverter.DoubleToInt64Bits(Sum(workers)));
    }

    [Fact]
    public void Workers_are_named_and_flush_subnormals()
    {
        var pool = new WorkPool(2, NoAge());
        string? name = null; bool? flushed = null;
        pool.Submit(JobClass.Mix, () => { name = Thread.CurrentThread.Name; flushed = FlushToZero.IsOn; });
        Assert.True(pool.Stop());
        Assert.StartsWith("WorkPool.", name);
        // Where the platform cannot flush at all there is nothing to ask of the worker.
        if (FlushToZero.TryRead(out _)) Assert.True(flushed);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(8, 5)]
    [InlineData(12, 8)]
    [InlineData(16, 11)]
    [InlineData(24, 17)]
    [InlineData(32, 25)]
    public void The_reserve_scales_with_the_machine_up_to_seven(int cpus, int workers)
    {
        Assert.Equal(workers, WorkPool.CoresFor(cpus, WorkPool.ReservedFor(cpus)));
    }

    [Fact]
    public void The_default_size_leaves_the_reserve_and_keeps_two()
    {
        if (System.Environment.GetEnvironmentVariable("OPENFPS_POOL_CORES") != null) return;
        Assert.Equal(WorkPool.DefaultMinimum, WorkPool.DefaultCores(reserved: 10_000));
        int cpus = WorkPool.AvailableCpus();
        Assert.InRange(cpus, 1, System.Environment.ProcessorCount);
        Assert.Equal(WorkPool.CoresFor(cpus, WorkPool.ReservedFor(cpus)), WorkPool.DefaultCores());
        var pool = new WorkPool(6);
        Assert.Equal(3, pool.Floor);
        Assert.Equal(3, pool.TraceLeases);
        Assert.True(pool.Stop());
    }

    [Fact]
    public void A_lane_is_a_real_time_thread_outside_the_workers_that_ends_with_the_pool()
    {
        var pool = new WorkPool(3, NoAge());
        int polls = 0; var names = new ConcurrentBag<string>(); bool? flushed = null;
        Assert.True(pool.StartLanes("TestLane", 2, id =>
        {
            names.Add(Thread.CurrentThread.Name!); flushed ??= FlushToZero.IsOn;
            Interlocked.Increment(ref polls);
            return false;
        }));
        Assert.Equal(2, pool.Lanes);
        Assert.Equal(3, pool.Cores);
        // One set of lanes a pool: a second ask is refused.
        Assert.False(pool.StartLanes("Other", 1, _ => false));
        Await(() => Volatile.Read(ref polls) >= 10 && names.Distinct().Count() == 2);
        Assert.True(pool.Stop());
        Assert.Equal(0, pool.Lanes);
        Assert.Equal(new[] { "TestLane0", "TestLane1" }, names.Distinct().OrderBy(n => n).ToArray());
        if (FlushToZero.TryRead(out _)) Assert.True(flushed);
        int after = Volatile.Read(ref polls);
        Thread.Sleep(20);
        Assert.Equal(after, Volatile.Read(ref polls));
        Assert.False(pool.StartLanes("Late", 1, _ => false));
    }

    [Fact]
    public void A_lane_that_throws_goes_on_and_a_manual_pool_has_none()
    {
        var pool = new WorkPool(2, NoAge());
        int polls = 0;
        Assert.True(pool.StartLanes("Thrower", 1, _ => { if (Interlocked.Increment(ref polls) < 3) throw new InvalidOperationException("x"); return false; }));
        Await(() => Volatile.Read(ref polls) >= 5);
        Assert.True(pool.Stop());
        var manual = new WorkPool(2, new WorkPoolOptions { Manual = true });
        Assert.False(manual.StartLanes("None", 1, _ => false));
        Assert.Equal(0, manual.Lanes);
    }
}
