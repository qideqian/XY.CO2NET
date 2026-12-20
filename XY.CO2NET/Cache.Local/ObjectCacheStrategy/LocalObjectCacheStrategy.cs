using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
#if !net48
using Microsoft.Extensions.Caching.Memory;
#endif

namespace XY.CO2NET.Cache
{
    /// <summary>
    /// 本地容器缓存策略
    /// </summary>
    public class LocalObjectCacheStrategy : BaseCacheStrategy, ILocalObjectCacheStrategy
    {
        #region 数据源

#if net48
        private System.Web.Caching.Cache _cache = LocalObjectCacheHelper.LocalObjectCache;
#else
        private IMemoryCache _cache = LocalObjectCacheHelper.LocalObjectCache;
        /// <summary>同步缓存项和键索引的变更，防止枚举时列表被其他线程修改。</summary>
        private readonly object _keyStoreLock = new object();
#endif

        #endregion

        #region 单例

        ///<summary>
        /// LocalCacheStrategy的构造函数
        ///</summary>
        LocalObjectCacheStrategy()
        {
        }

        // PublicationOnly 不会缓存第一次因服务未注册而发生的异常。
        private static readonly Lazy<LocalObjectCacheStrategy> Shared = new Lazy<LocalObjectCacheStrategy>(
            () => new LocalObjectCacheStrategy(), System.Threading.LazyThreadSafetyMode.PublicationOnly);

        /// <summary>返回已初始化的本地缓存策略，缺少服务时可在补齐注册后重试。</summary>
        public static LocalObjectCacheStrategy Instance => Shared.Value;

        #endregion

        #region IObjectCacheStrategy 成员

        //public IContainerCacheStrategy ContainerCacheStrategy
        //{
        //    get { return LocalContainerCacheStrategy.Instance; }
        //}

        #region 同步方法
        /// <summary>写入缓存，过期或被淘汰的键重新写入时只保留一条索引。</summary>
        public void Set(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            if (key == null || value == null)
            {
                return;
            }

            var finalKey = base.GetFinalKey(key, isFullKey);

#if net48
            _cache[finalKey] = value;
#else
            lock (_keyStoreLock)
            {
                var indexKey = LocalObjectCacheHelper.GetKeyStoreKey(this);
                if (expiry.HasValue)
                {
                    _cache.Set(finalKey, value, expiry.Value);
                }
                else
                {
                    _cache.Set(finalKey, value);
                }

                var keys = _cache.GetOrCreate(indexKey, _ => new CacheKeyList());
                keys.Track(finalKey);
            }
#endif
        }

        /// <summary>移除缓存项，并同步清理当前命名空间的键索引。</summary>
        public void RemoveFromCache(string key, bool isFullKey = false)
        {
            var cacheKey = GetFinalKey(key, isFullKey);
#if net48
            _cache.Remove(cacheKey);
#else
            lock (_keyStoreLock)
            {
                _cache.Remove(cacheKey);
                _cache.Get<CacheKeyList>(LocalObjectCacheHelper.GetKeyStoreKey(this))?.Forget(cacheKey);
            }
#endif
        }

        public object Get(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            if (!CheckExisted(key, isFullKey))
            {
                return null;
                //InsertToCache(key, new ContainerItemCollection());
            }

            var cacheKey = GetFinalKey(key, isFullKey);

#if net48
            return _cache[cacheKey];
#else
            return _cache.Get(cacheKey);
#endif
        }

        /// <summary>
        /// 返回指定缓存键的对象，并强制指定类型
        /// </summary>
        /// <param name="key">缓存键</param>
        /// <param name="isFullKey">是否已经是完整的Key，如果不是，则会调用一次GetFinalKey()方法</param>
        /// <returns></returns>
        public T Get<T>(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return default(T);
            }

            if (!CheckExisted(key, isFullKey))
            {
                return default(T);
                //InsertToCache(key, new ContainerItemCollection());
            }
            var cacheKey = GetFinalKey(key, isFullKey);
#if net48
            return (T)_cache[cacheKey];
#else
            return _cache.Get<T>(cacheKey);
#endif
        }

        /// <summary>返回读取时仍然存在的缓存项，排除过期或已被底层缓存淘汰的条目。</summary>
        public IDictionary<string, object> GetAll()
        {
            IDictionary<string, object> data = new Dictionary<string, object>();
#if net48
            IDictionaryEnumerator cacheEnum = System.Web.HttpRuntime.Cache.GetEnumerator();

            while (cacheEnum.MoveNext())
            {
                data[cacheEnum.Key as string] = cacheEnum.Value;
            }
#else
            ReadLiveEntries(data);
#endif
            return data;
        }

#if !net48
        /// <summary>保留原有 List 读取方式和写入顺序，使用集合为重复写入去重。</summary>
        private sealed class CacheKeyList : List<string>
        {
            private readonly HashSet<string> _known = new HashSet<string>();

            /// <summary>首次写入某个键时追加到列表。</summary>
            public void Track(string key)
            {
                if (_known.Add(key))
                {
                    Add(key);
                }
            }

            /// <summary>删除已移除的缓存键。</summary>
            public void Forget(string key)
            {
                if (_known.Remove(key))
                {
                    Remove(key);
                }
            }

            /// <summary>遍历时一并剔除失效键，避免逐项删除造成多次列表移动。</summary>
            public void RemoveMissing(Predicate<string> missing)
            {
                RemoveAll(key => missing(key) && _known.Remove(key));
            }
        }

        /// <summary>同步清理失效键并计数，按需将有效项复制到结果字典中。</summary>
        private int ReadLiveEntries(IDictionary<string, object> data = null)
        {
            lock (_keyStoreLock)
            {
                var keys = _cache.Get<CacheKeyList>(LocalObjectCacheHelper.GetKeyStoreKey(this));
                if (keys == null)
                {
                    return 0;
                }

                keys.RemoveMissing(key =>
                {
                    if (!_cache.TryGetValue(key, out var value))
                    {
                        return true;
                    }
                    if (data != null)
                    {
                        data[key] = value;
                    }
                    return false;
                });
                return keys.Count;
            }
        }
#endif

        public bool CheckExisted(string key, bool isFullKey = false)
        {
            var cacheKey = GetFinalKey(key, isFullKey);

#if net48
            return _cache.Get(cacheKey) != null;
#else
            return _cache.Get(cacheKey) != null;
#endif
        }

        /// <summary>统计当前缓存中仍然存在的条目。</summary>
        public long GetCount()
        {
#if net48
            return _cache.Count;
#else
            return ReadLiveEntries();
#endif
        }

        public void Update(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            Set(key, value, expiry, isFullKey);
        }

        #endregion

        #region 异步方法
        public async Task SetAsync(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            await Task.Factory.StartNew(() => Set(key, value, expiry, isFullKey)).ConfigureAwait(false);
        }

        public async Task RemoveFromCacheAsync(string key, bool isFullKey = false)
        {
            await Task.Factory.StartNew(() => RemoveFromCache(key, isFullKey)).ConfigureAwait(false);
        }

        public async Task<object> GetAsync(string key, bool isFullKey = false)
        {
            return await Task.Factory.StartNew(() => Get(key, isFullKey)).ConfigureAwait(false);
        }

        /// <summary>
        /// 返回指定缓存键的对象，并强制指定类型
        /// </summary>
        /// <param name="key">缓存键</param>
        /// <param name="isFullKey">是否已经是完整的Key，如果不是，则会调用一次GetFinalKey()方法</param>
        /// <returns></returns>
        public async Task<T> GetAsync<T>(string key, bool isFullKey = false)
        {
            return await Task.Factory.StartNew(() => Get<T>(key, isFullKey)).ConfigureAwait(false);
        }

        public async Task<IDictionary<string, object>> GetAllAsync()
        {
            return await Task.Factory.StartNew(() => GetAll()).ConfigureAwait(false);
        }

        public async Task<bool> CheckExistedAsync(string key, bool isFullKey = false)
        {
            return await Task.Factory.StartNew(() => CheckExisted(key, isFullKey)).ConfigureAwait(false);
        }

        public async Task<long> GetCountAsync()
        {
            return await Task.Factory.StartNew(() => GetCount()).ConfigureAwait(false);
        }

        public async Task UpdateAsync(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            await Task.Factory.StartNew(() => Update(key, value, expiry, isFullKey)).ConfigureAwait(false);
        }
        #endregion
        #endregion

        #region ICacheLock

        public override ICacheLock BeginCacheLock(string resourceName, string key, int retryCount = 0, TimeSpan retryDelay = new TimeSpan())
        {
            return LocalCacheLock.CreateAndLock(this, resourceName, key, retryCount, retryDelay);
        }

        public override async Task<ICacheLock> BeginCacheLockAsync(string resourceName, string key, int retryCount = 0, TimeSpan retryDelay = new TimeSpan())
        {
            return await LocalCacheLock.CreateAndLockAsync(this, resourceName, key, retryCount, retryDelay).ConfigureAwait(false);
        }
        #endregion
    }
}
