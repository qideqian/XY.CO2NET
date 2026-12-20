using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace XY.CO2NET.Cache
{
    /// <summary>
    /// 本地锁
    /// </summary>
    public class LocalCacheLock : BaseCacheLock
    {
        private LocalObjectCacheStrategy _localStrategy;

        //这里必须为非公开的构造函数，使用 Create() 方法创建
        protected LocalCacheLock(LocalObjectCacheStrategy strategy, string resourceName, string key,
            int? retryCount = null, TimeSpan? retryDelay = null)
            : base(strategy, resourceName, key, retryCount ?? 0, retryDelay ?? TimeSpan.FromMilliseconds(10))
        {
            _localStrategy = strategy;
        }

        /// <summary>
        /// 按资源名称记录当前持有者的标记，不强引用锁实例，以便实例仍可被回收。
        /// </summary>
        private static readonly Dictionary<string, object> LockPool = new Dictionary<string, object>();
        /// <summary>
        /// 当前锁实例的持有者标记，区分同一资源先后发放的锁。
        /// </summary>
        private readonly object _owner = new object();
        /// <summary>
        /// 随机数
        /// </summary>
        private static readonly Random _rnd = new Random();
        /// <summary>
        /// 读取LockPool时的锁
        /// </summary>
        private static readonly object lookPoolLock = new object();

        #region 同步方法

        /// <summary>
        /// 创建 LocalCacheLock 实例，并立即尝试获得锁
        /// </summary>
        /// <param name="strategy">LocalObjectCacheStrategy</param>
        /// <param name="resourceName"></param>
        /// <param name="key"></param>
        /// <param name="retryCount"></param>
        /// <param name="retryDelay"></param>
        /// <returns></returns>
        public static ICacheLock CreateAndLock(IBaseCacheStrategy strategy, string resourceName, string key, int? retryCount = null, TimeSpan? retryDelay = null)
        {
            return new LocalCacheLock(strategy as LocalObjectCacheStrategy, resourceName, key, retryCount, retryDelay).Lock();
        }

        /// <summary>
        /// 尝试获取锁。未成功时按原重试上限同步等待。
        /// </summary>
        /// <returns></returns>
        public override ICacheLock Lock()
        {
            for (int attempt = 0; attempt < _retryCount; attempt++)
            {
                if (TryAcquire()) return this;
                if (attempt + 1 < _retryCount) Thread.Sleep(GetRetryDelay());
            }
            LockSuccessful = false;
            return this;
        }

        /// <summary>在同一临界区内检查持有者和登记资源，重复申请同一实例时保持成功状态。</summary>
        private bool TryAcquire()
        {
            lock (lookPoolLock)
            {
                if (disposed) throw new ObjectDisposedException(nameof(LocalCacheLock));
                if (LockPool.TryGetValue(_resourceName, out var owner))
                {
                    if (!ReferenceEquals(owner, _owner)) return false;
                }
                else
                {
                    LockPool.Add(_resourceName, _owner);
                }
                LockSuccessful = true;
                return true;
            }
        }

        /// <summary>为同步和异步重试生成相同范围的随机退避时间，单位为毫秒。</summary>
        private int GetRetryDelay()
        {
            lock (lookPoolLock)
            {
                return _rnd.Next((int)_retryDelay.TotalMilliseconds);
            }
        }

        /// <summary>
        /// 仅释放当前实例持有的锁。手动释放后再调用 Dispose 不影响后续持有者。
        /// </summary>
        public override void UnLock()
        {
            lock (lookPoolLock)
            {
                if (LockPool.TryGetValue(_resourceName, out var owner) && ReferenceEquals(owner, _owner))
                {
                    LockPool.Remove(_resourceName);
                }
            }
        }

        #endregion

        #region 异步方法

        /// <summary>
        /// 【异步方法】创建 LocalCacheLock 实例，并立即尝试获得锁
        /// </summary>
        /// <param name="strategy">LocalObjectCacheStrategy</param>
        /// <param name="resourceName"></param>
        /// <param name="key"></param>
        /// <param name="retryCount"></param>
        /// <param name="retryDelay"></param>
        /// <returns></returns>
        public static async Task<ICacheLock> CreateAndLockAsync(IBaseCacheStrategy strategy, string resourceName, string key, int? retryCount = null, TimeSpan? retryDelay = null)
        {
            return await new LocalCacheLock(strategy as LocalObjectCacheStrategy, resourceName, key, retryCount, retryDelay).LockAsync().ConfigureAwait(false);
        }

        /// <summary>竞争期间异步等待，让调用线程能继续运行并释放已持有的锁。</summary>
        public override async Task<ICacheLock> LockAsync()
        {
            for (int attempt = 0; attempt < _retryCount; attempt++)
            {
                if (TryAcquire()) return this;
                if (attempt + 1 < _retryCount) await Task.Delay(GetRetryDelay()).ConfigureAwait(false);
            }
            LockSuccessful = false;
            return this;
        }

        /// <summary>释放当前实例持有的资源，无需额外排队。</summary>
        public override Task UnLockAsync()
        {
            UnLock();
            return Task.CompletedTask;
        }
        #endregion
    }
}
