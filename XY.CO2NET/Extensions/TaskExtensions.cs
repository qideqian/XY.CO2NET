using System.Collections.Generic;
using System.Linq;

namespace System.Threading.Tasks
{
    /// <summary>
    /// 任务扩展
    /// </summary>
    public static class TaskExtensions
    {
        /// <summary>
        /// 在总尝试次数上限内执行，首次成功即返回；函数抛出的异常（包括取消异常）也会触发下一次尝试。
        /// string pageContents = await RetryOnFault(() => DownloadStringTaskAsync(url), 3);
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="function">执行的方法</param>
        /// <param name="maxTries">总尝试次数上限，包含首次执行；小于或等于 0 时不执行函数并返回 default(T)。</param>
        /// <returns>首次成功的结果；尝试耗尽时传播最后一次异常；未尝试时为 default(T)。</returns>
        public static T RetryOnFault<T>(Func<T> function, int maxTries)
        {
            for (int i = 0; i < maxTries; i++)
            {
                try { return function(); }
                catch { if (i == maxTries - 1) throw; }
            }
            return default(T);
        }

        /// <summary>
        /// 在总尝试次数上限内等待函数返回的任务，首次成功即返回；函数或任务的异常（包括取消异常）也会触发下一次尝试。
        /// string pageContents = await RetryOnFault(() => DownloadStringTaskAsync(url), 3);
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="function">执行的方法</param>
        /// <param name="maxTries">总尝试次数上限，包含首次执行；小于或等于 0 时不执行函数并返回 default(T)。</param>
        /// <returns>首次成功的结果；尝试耗尽时传播最后一次异常；未尝试时为 default(T)。</returns>
        public static async Task<T> RetryOnFault<T>(Func<Task<T>> function, int maxTries)
        {
            for (int i = 0; i < maxTries; i++)
            {
                try { return await function().ConfigureAwait(false); }
                catch { if (i == maxTries - 1) throw; }
            }
            return default(T);
        }

        /// <summary>
        /// 在总尝试次数上限内等待函数返回的任务，首次成功即返回；函数或任务的异常（包括取消异常）也会触发下一次尝试。
        /// string pageContents = await RetryOnFault(() => DownloadStringTaskAsync(url), 3, () => Task.Delay(1000));
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="function">执行的方法</param>
        /// <param name="maxTries">总尝试次数上限，包含首次执行；小于或等于 0 时不执行函数并返回 default(T)。</param>
        /// <param name="retryWhen">仅在非最后一次尝试失败后调用并等待；其异常直接传播，不再继续尝试。</param>
        /// <returns>首次成功的结果；尝试耗尽时传播最后一次异常；未尝试时为 default(T)。</returns>
        public static async Task<T> RetryOnFault<T>(Func<Task<T>> function, int maxTries, Func<Task> retryWhen)
        {
            for (int i = 0; i < maxTries; i++)
            {
                try { return await function().ConfigureAwait(false); }
                catch { if (i == maxTries - 1) throw; }
                await retryWhen().ConfigureAwait(false);
            }
            return default(T);
        }

        /// <summary>
        /// 调用各任务工厂并等待任一任务完成（成功、失败或取消），随后请求共享令牌取消，再等待该已完成任务。
        /// 不等待其余任务结束；返回的是 WhenAny 选中的已完成任务的结果或异常，并非首个成功结果。
        /// 工厂同步抛出异常时也会取消已启动的任务。取消回调异常按原约定向调用方传播。
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="functions"></param>
        /// <returns></returns>
        public static async Task<T> NeedOnlyOne<T>(params Func<CancellationToken, Task<T>>[] functions)
        {
            if (functions == null) throw new ArgumentNullException(nameof(functions));
            var tasks = new List<Task<T>>(functions.Length);
            var cts = new CancellationTokenSource();
            Task<T> completed;
            try
            {
                foreach (var function in functions)
                {
                    var task = function(cts.Token);
                    if (task == null) throw new ArgumentException("任务工厂不能返回 null。", nameof(functions));
                    tasks.Add(task);
                }
                completed = await Task.WhenAny(tasks).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    cts.Cancel();
                }
                finally
                {
                    // 不阻塞首个结果。其余任务退出后再释放令牌源，并观察它们可能产生的异常。
                    _ = Task.WhenAll(tasks).ContinueWith(all =>
                    {
                        _ = all.Exception;
                        cts.Dispose();
                    }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                }
            }
            return await completed.ConfigureAwait(false);
        }

        /// <summary>
        /// 交错操作
        /// 处理大型任务集时，如果使用 WhenAny 方法支持交错方案，可能存在潜在性能问题。
        /// 每次调用 WhenAny 都会向每个任务注册延续。 对于 N 个任务，这将导致在交错操作的操作期间创建 O(N2) 次延续。
        /// 如果处理大型任务集，则可以使用连结符（以下示例中的 Interleaved）来解决性能问题
        /// 
        /// IEnumerable&lt;Task&lt;int&gt;&gt; tasks = ...;
        /// foreach(var task in Interleaved(tasks))
        /// {
        ///     int result = await task;
        ///     …
        /// }
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="tasks"></param>
        /// <returns></returns>
        static IEnumerable<Task<T>> Interleaved<T>(IEnumerable<Task<T>> tasks)
        {
            var inputTasks = tasks.ToList();
            var sources = (from _ in Enumerable.Range(0, inputTasks.Count)
                           select new TaskCompletionSource<T>()).ToList();
            int nextTaskIndex = -1;
            foreach (var inputTask in inputTasks)
            {
                inputTask.ContinueWith(completed =>
                {
                    var source = sources[Interlocked.Increment(ref nextTaskIndex)];
                    if (completed.IsFaulted)
                        source.TrySetException(completed.Exception.InnerExceptions);
                    else if (completed.IsCanceled)
                        source.TrySetCanceled();
                    else
                        source.TrySetResult(completed.Result);
                }, CancellationToken.None,
                   TaskContinuationOptions.ExecuteSynchronously,
                   TaskScheduler.Default);
            }
            return from source in sources
                   select source.Task;
        }

        /// <summary>
        /// 首个任务失败时立即传播异常；无失败时等待全部结束，有取消则取消，否则按传入顺序返回结果。
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="tasks">任务序列，不能包含 null。</param>
        /// <returns>空序列直接返回空数组。</returns>
        public static Task<T[]> WhenAllOrFirstException<T>(IEnumerable<Task<T>> tasks)
        {
            var inputs = tasks.ToArray();
            if (inputs.Length == 0) return Task.FromResult(Array.Empty<T>());
            if (inputs.Any(task => task == null))
                throw new ArgumentException("任务集合不能包含 null。", nameof(tasks));

            var remaining = inputs.Length;
            var tcs = new TaskCompletionSource<T[]>(TaskCreationOptions.RunContinuationsAsynchronously);

            // 即使结果已返回，后续失败的异常也要被观察。
            void OnCompleted(Task<T> completed)
            {
                if (completed.IsFaulted)
                    tcs.TrySetException(completed.Exception.InnerExceptions);

                if (Interlocked.Decrement(ref remaining) != 0 || tcs.Task.IsCompleted) return;
                if (inputs.Any(t => t.IsCanceled))
                    tcs.TrySetCanceled();
                else
                    tcs.TrySetResult(inputs.Select(t => t.Result).ToArray());
            }

            foreach (var task in inputs)
                task.ContinueWith(OnCompleted, CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return tcs.Task;
        }
    }
}
