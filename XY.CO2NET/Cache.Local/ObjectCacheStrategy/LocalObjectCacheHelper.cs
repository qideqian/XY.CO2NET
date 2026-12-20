
#if !net48
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
#endif
using System;
using System.Collections.Generic;
using XY.CO2NET.Exceptions;

namespace XY.CO2NET.Cache
{
    /// <summary>
    /// 全局静态数据源帮助类
    /// </summary>
    public static class LocalObjectCacheHelper
    {
#if net48
        /// <summary>
        /// 所有数据集合的列表
        /// </summary>
        public static System.Web.Caching.Cache LocalObjectCache { get; set; }

        static LocalObjectCacheHelper()
        {
            LocalObjectCache = System.Web.HttpRuntime.Cache;
        }
#else
        private static readonly object InitializationLock = new object();
        private static volatile IMemoryCache _localObjectCache;

        /// <summary>
        /// 首次使用时解析进程内缓存。初始化失败后允许调用方补齐服务再试。
        /// </summary>
        public static IMemoryCache LocalObjectCache
        {
            get
            {
                if (_localObjectCache != null) return _localObjectCache;
                lock (InitializationLock)
                {
                    if (_localObjectCache != null) return _localObjectCache;
                    try
                    {
                        _localObjectCache = XYDI.GetServiceProvider().GetRequiredService<IMemoryCache>();
                        return _localObjectCache;
                    }
                    catch (Exception ex)
                    {
                        // 日志写入也依赖缓存锁，初始化失败时不要递归排入日志队列。
                        throw new CacheException("无法初始化本地缓存，请在首次使用前调用 services.AddMemoryCache() 和 services.AddXYGlobalServices(configuration)。", ex, logged: true);
                    }
                }
            }
        }

        /// <summary>
        /// .NET Core 的 MemoryCache 不提供遍历所有项目的方法，因此这里做一个储存Key的地方
        /// </summary>
        public static Dictionary<string, DateTimeOffset> Keys { get; set; } = new Dictionary<string, DateTimeOffset>();

        static LocalObjectCacheHelper()
        {

        }

        /// <summary>
        /// 获取储存Keys信息的缓存键
        /// </summary>
        /// <param name="cacheStrategy"></param>
        /// <returns></returns>
        public static string GetKeyStoreKey(BaseCacheStrategy cacheStrategy)
        {
            var keyStoreFinalKey = cacheStrategy.GetFinalKey("CO2NET_KEY_STORE");
            return keyStoreFinalKey;
        }
#endif
    }
}
