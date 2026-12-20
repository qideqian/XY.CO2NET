namespace XY.CO2NET.Helpers.Function.Tests;

/// <summary>以相同用例检验按键及单例两种防抖、节流接口。</summary>
[TestClass, DoNotParallelize]
public class FunctionHelperTests
{
    /// <summary>选择对应的防抖入口。</summary>
    private static void Debounce(bool instance, int delay, Action action)
    {
        if (instance)
            Function2Helper.Instance.DebounceByTimer(delay, action);
        else
            FunctionHelper.DebounceByTimer("debounce", delay, action);
    }

    /// <summary>选择对应的节流入口。</summary>
    private static void Throttle(bool instance, int delay, Action action)
    {
        if (instance)
            Function2Helper.Instance.Throttle(delay, action);
        else
            FunctionHelper.Throttle("throttle", delay, action);
    }

    /// <summary>第一次调用便应启动，回调中可安排下一次调用。</summary>
    [DataTestMethod, Timeout(5000)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SingleCallAndRescheduleFromCallback(bool instance)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Debounce(instance, 10, () => Debounce(instance, 10, () => done.TrySetResult(true)));
        Assert.AreSame(done.Task, await Task.WhenAny(done.Task, Task.Delay(1500)));
    }

    /// <summary>后一次调用同时更新委托和间隔，不能执行旧回调。</summary>
    [DataTestMethod, Timeout(5000)]
    [DataRow(false)]
    [DataRow(true)]
    public async Task LatestCallReplacesActionAndDelay(bool instance)
    {
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        Debounce(instance, 10000, () => done.TrySetResult(1));
        Debounce(instance, 10, () => done.TrySetResult(2));
        Assert.AreSame(done.Task, await Task.WhenAny(done.Task, Task.Delay(1500)));
        Assert.AreEqual(2, await done.Task);
    }

    /// <summary>执行中的调用占有当前周期，重入不能再次执行；零间隔结束后可立即再用。</summary>
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThrottleSuppressesReentryAndReleasesZeroDelay(bool instance)
    {
        var count = 0;
        Throttle(instance, 0, () =>
        {
            count++;
            Throttle(instance, 0, () => count += 10);
        });
        Assert.AreEqual(1, count);
        Throttle(instance, 0, () => count++);
        Assert.AreEqual(2, count);
    }

    /// <summary>异常必须向调用者传播，并且不能永久占用节流位置。</summary>
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThrottleReleasesAfterActionFailure(bool instance)
    {
        Assert.ThrowsException<InvalidOperationException>(() =>
            Throttle(instance, 1000, () => throw new InvalidOperationException()));
        var called = false;
        Throttle(instance, 0, () => called = true);
        Assert.IsTrue(called);
    }

    /// <summary>在并发调用期间只放行同一键的第一个委托，其他键不受影响。</summary>
    [TestMethod, Timeout(5000)]
    public async Task ThrottleReservesOnlyTheActiveKey()
    {
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var count = 0;
        var first = Task.Run(() => FunctionHelper.Throttle("first", 0, () =>
        {
            Interlocked.Increment(ref count);
            entered.Set();
            release.Wait(3000);
        }));
        try
        {
            Assert.IsTrue(entered.Wait(1500));
            FunctionHelper.Throttle("first", 0, () => Interlocked.Increment(ref count));
            FunctionHelper.Throttle("second", 0, () => Interlocked.Add(ref count, 10));
            Assert.AreEqual(11, count);
        }
        finally
        {
            release.Set();
            await first;
        }
    }
}
