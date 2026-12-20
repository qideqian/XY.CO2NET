extern alias XYCore;
using Tasks = XYCore::System.Threading.Tasks.TaskExtensions;

namespace XY.CO2NETTests;

/// <summary>验证任务聚合的各类终态以及失败时提前返回的行为。</summary>
[TestClass]
public class TaskExtensionsTests
{
    /// <summary>后续工厂同步失败时也要通知已经运行的任务退出。</summary>
    [TestMethod, Timeout(5000)]
    public async Task FactoryFailureCancelsStartedTasks()
    {
        var started = new TaskCompletionSource<int>();
        var failure = new InvalidOperationException("启动失败");
        var actual = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => Tasks.NeedOnlyOne<int>(
            token =>
            {
                token.Register(() => started.TrySetCanceled());
                return started.Task;
            },
            _ => throw failure));
        Assert.AreSame(failure, actual);
        Assert.IsTrue(started.Task.IsCanceled);
    }

    /// <summary>首个结果返回时无需等待不响应取消的任务。</summary>
    [TestMethod, Timeout(5000)]
    public async Task FirstResultDoesNotWaitForOtherTasks()
    {
        var pending = new TaskCompletionSource<int>();
        try
        {
            var result = await Tasks.NeedOnlyOne(_ => pending.Task, _ => Task.FromResult(7));
            Assert.AreEqual(7, result);
        }
        finally
        {
            pending.TrySetResult(0);
        }
    }

    /// <summary>没有待处理任务时直接得到空数组。</summary>
    [TestMethod]
    public void EmptyInputCompletesImmediately()
    {
        var result = Tasks.WhenAllOrFirstException(Array.Empty<Task<int>>());
        Assert.IsTrue(result.IsCompleted);
        Assert.AreEqual(0, result.Result.Length);
    }

    /// <summary>任务按不同顺序完成，结果仍按传入顺序排列。</summary>
    [TestMethod, Timeout(5000)]
    public async Task SuccessPreservesInputOrder()
    {
        var first = new TaskCompletionSource<int>();
        var result = Tasks.WhenAllOrFirstException(new[] { first.Task, Task.FromResult(2) });
        Assert.IsFalse(result.IsCompleted);
        first.SetResult(1);
        CollectionAssert.AreEqual(new[] { 1, 2 }, await result);
    }

    /// <summary>没有失败时，所有输入结束后应传播取消状态。</summary>
    [TestMethod, Timeout(5000)]
    public async Task CancellationWithoutFailureCompletes()
    {
        var canceled = Task.FromCanceled<int>(new CancellationToken(true));
        var result = Tasks.WhenAllOrFirstException(new[] { canceled, Task.FromResult(1) });
        await Task.WhenAny(result, Task.Delay(1500));
        Assert.IsTrue(result.IsCanceled);
    }

    /// <summary>失败优先于取消，无须等待最后一个任务。</summary>
    [TestMethod, Timeout(5000)]
    public async Task FaultDoesNotWaitForRemainingWork()
    {
        var pending = new TaskCompletionSource<int>();
        var fault = new InvalidOperationException("失败");
        var result = Tasks.WhenAllOrFirstException(new[] {
            Task.FromCanceled<int>(new CancellationToken(true)), Task.FromException<int>(fault), pending.Task
        });
        try
        {
            var actual = await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => result);
            Assert.AreSame(fault, actual);
        }
        finally
        {
            pending.TrySetResult(2);
        }
    }
}
