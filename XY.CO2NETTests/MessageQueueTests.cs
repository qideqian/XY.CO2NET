using XY.CO2NET.MessageQueue;
using XY.CO2NET.Trace;
using XY.CO2NET;

namespace XY.CO2NETTests;

/// <summary>校验队列按键合并、回调重入和处理状态的约定。</summary>
[TestClass, DoNotParallelize]
public class MessageQueueTests
{
    /// <summary>等长日志均须入队，队列返回时文件已关闭；回调异常不能阻断后续任务。</summary>
    [TestMethod, Timeout(10000)]
    public void FlushFinishesEveryLogBeforeReturning()
    {
        var originalRoot = Config.RootDictionaryPath;
        var debug = Config.IsDebug;
        var callback = XYTrace.OnLogFunc;
        var directory = Path.Combine(Path.GetTempPath(), "xy-trace-" + Guid.NewGuid().ToString("N"));
        try
        {
            var callbacks = 0;
            Config.RootDictionaryPath = directory;
            Config.IsDebug = true;
            XYTrace.OnLogFunc = () =>
            {
                callbacks++;
                if (callbacks == 1) throw new InvalidOperationException("测试回调异常");
            };
            for (int i = 0; i < 24; i++)
                XYTrace.Log($"记录-{i:D2}。");

            XYMessageQueue.OperateQueue();
            Assert.AreEqual(24, callbacks);
            var files = Directory.GetFiles(directory, "*.log", SearchOption.AllDirectories);
            var content = string.Concat(files.Select(File.ReadAllText));
            for (int i = 0; i < 24; i++)
                StringAssert.Contains(content, $"记录-{i:D2}。");
        }
        finally
        {
            Config.RootDictionaryPath = originalRoot;
            Config.IsDebug = debug;
            XYTrace.OnLogFunc = callback;
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>同一键只执行首次入队的操作，所有调用者观察同一完成状态。</summary>
    [TestMethod]
    public void DuplicateKeyReturnsActualQueuedItem()
    {
        var queue = new XYMessageQueue();
        var count = 0;
        var first = queue.Add("job", () => count++);
        var second = queue.Add("JOB", () => count += 10);
        XYMessageQueue.OperateQueue();
        Assert.AreEqual(1, count);
        Assert.AreSame(first, second);
        Assert.IsTrue(second.Completed);
    }

    /// <summary>正在执行的回调移除自己并重新入队时，旧任务不能清除新任务。</summary>
    [TestMethod]
    public void ReplacedItemSurvivesCompletionOfPreviousItem()
    {
        var queue = new XYMessageQueue();
        var count = 0;
        queue.Add("replace", () =>
        {
            queue.Remove("replace", out _);
            queue.Add("replace", () => count++);
        });
        XYMessageQueue.OperateQueue();
        Assert.AreEqual(1, count);
        Assert.AreEqual(0, queue.GetCount());
    }

    /// <summary>回调再次请求处理队列时不能重复执行当前任务。</summary>
    [TestMethod]
    public void ReentrantFlushDoesNotRepeatCurrentAction()
    {
        var queue = new XYMessageQueue();
        var count = 0;
        queue.Add("reentrant", () =>
        {
            if (++count == 1)
                XYMessageQueue.OperateQueue();
        });
        XYMessageQueue.OperateQueue();
        Assert.AreEqual(1, count);
    }

    /// <summary>空字符串也是字典支持的键，不能阻塞整个队列。</summary>
    [TestMethod]
    public void EmptyKeyCanBeProcessed()
    {
        var queue = new XYMessageQueue();
        try
        {
            var item = queue.Add(string.Empty, () => { });
            XYMessageQueue.OperateQueue();
            Assert.IsTrue(item.Completed);
            Assert.AreEqual(0, queue.GetCount());
        }
        finally
        {
            queue.Remove(string.Empty, out _);
        }
    }
}
