using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using StackExchange.Redis;
using XY.CO2NET.MessageQueue;

namespace XY.CO2NET.Cache.Redis
{
    /// <summary>
    /// Redis的Object类型容器缓存（Key为String类型）
    /// </summary>
    public class RedisHashSetObjectCacheStrategy : BaseRedisObjectCacheStrategy, IRedisObjectCacheStrategy
    {
        /// <summary>
        /// Hash储存的Key和Field集合
        /// </summary>
        protected class HashKeyAndField
        {
            public string? Key { get; set; }
            public string? Field { get; set; }
        }

        #region 单例

        /// <summary>
        /// Redis 缓存策略
        /// </summary>
        RedisHashSetObjectCacheStrategy() : base()
        {

        }

        //静态SearchCache
        public static RedisHashSetObjectCacheStrategy Instance
        {
            get
            {
                return Nested.instance;//返回Nested类中的静态成员instance
            }
        }

        class Nested
        {
            static Nested()
            {
            }
            //将instance设为一个初始化的BaseCacheStrategy新实例
            internal static readonly RedisHashSetObjectCacheStrategy instance = new();
        }

        #endregion

        /// <summary>
        /// 获取Hash储存的Key和Field
        /// </summary>
        /// <param name="key"></param>
        /// <param name="isFullKey"></param>
        /// <returns></returns>
        protected HashKeyAndField GetHashKeyAndField(string key, bool isFullKey = false)
        {
            var finalFullKey = base.GetFinalKey(key, isFullKey);
            var index = finalFullKey.LastIndexOf(':');

            if (index == -1)
            {
                index = 0;
            }

            var hashKeyAndField = new HashKeyAndField()
            {
                Key = finalFullKey.Substring(0, index),
                Field = finalFullKey.Substring(index + 1/*排除:号*/, finalFullKey.Length - index - 1)
            };
            return hashKeyAndField;
        }

        /// <summary>普通键存放在命名空间根哈希，带冒号的键存放在其下的分组哈希。</summary>
        private (RedisKey Root, RedisValue Pattern) GetHashKeyRange()
        {
            var prefix = GetFinalKey("");
            // Redis 的匹配模式支持通配符，命名空间自身应按字面值匹配。
            var pattern = prefix.Replace("\\", "\\\\").Replace("*", "\\*")
                .Replace("?", "\\?").Replace("[", "\\[").Replace("]", "\\]");
            return (prefix.Substring(0, prefix.Length - 1), pattern + "*");
        }

        /// <summary>枚举当前命名空间的哈希键，排除同库的普通字符串等类型，并对扫描结果去重。</summary>
        private IEnumerable<RedisKey> EnumerateHashKeys()
        {
            var (root, pattern) = GetHashKeyRange();
            if (_cacheDatabase.KeyType(root) == RedisType.Hash)
            {
                yield return root;
            }

            var seen = new HashSet<RedisKey>();
            foreach (var key in GetServer().Keys(database: _cacheDatabase.Database, pattern: pattern))
            {
                if (seen.Add(key) && _cacheDatabase.KeyType(key) == RedisType.Hash)
                {
                    yield return key;
                }
            }
        }

        /// <summary>异步枚举根哈希和分组哈希，沿用同步方法的类型过滤和去重规则。</summary>
        private async IAsyncEnumerable<RedisKey> EnumerateHashKeysAsync()
        {
            var (root, pattern) = GetHashKeyRange();
            if (await _cacheDatabase.KeyTypeAsync(root).ConfigureAwait(false) == RedisType.Hash)
            {
                yield return root;
            }

            var seen = new HashSet<RedisKey>();
            var keys = GetServer().KeysAsync(database: _cacheDatabase.Database, pattern: pattern);
            await foreach (var key in keys.ConfigureAwait(false))
            {
                if (seen.Add(key) && await _cacheDatabase.KeyTypeAsync(key).ConfigureAwait(false) == RedisType.Hash)
                {
                    yield return key;
                }
            }
        }

        /// <summary>恢复每个哈希字段对应的完整业务键和反序列化值。</summary>
        private static void AddEntries(IDictionary<string, object> data, RedisKey key, HashEntry[] entries)
        {
            foreach (var entry in entries)
            {
                data[key.ToString() + ":" + entry.Name] = entry.Value.ToString().DeserializeFromCache();
            }
        }

        #region 实现 IBaseObjectCacheStrategy 接口

        #region 同步方法

        /// <summary>
        /// 
        /// </summary>
        /// <param name="key"></param>
        /// <param name="isFullKey">是否已经是完整的Key</param>
        /// <returns></returns>
        public override bool CheckExisted(string key, bool isFullKey = false)
        {
            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);

            return _cacheDatabase.HashExists(hashKeyAndField.Key, hashKeyAndField.Field);
        }

        public override object Get(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null!;
            }

            if (!CheckExisted(key, isFullKey))
            {
                return null!;
            }

            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);

            var value = _cacheDatabase.HashGet(hashKeyAndField.Key, hashKeyAndField.Field);
            if (value.HasValue)
            {
                return value.ToString().DeserializeFromCache();
            }
            return value;
        }

        public override T Get<T>(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return default!;
            }

            if (!CheckExisted(key, isFullKey))
            {
                return default!;
            }

            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);

            var value = _cacheDatabase.HashGet(hashKeyAndField.Key, hashKeyAndField.Field);
            if (value.HasValue)
            {
                return value.ToString().DeserializeFromCache<T>();
            }

            return default!;
        }

        /// <summary>按完整缓存键返回当前命名空间内根哈希和分组哈希的全部字段。</summary>
        public override IDictionary<string, object> GetAll()
        {
            var dic = new Dictionary<string, object>();
            foreach (var key in EnumerateHashKeys())
            {
                AddEntries(dic, key, _cacheDatabase.HashGetAll(key));
            }
            return dic;
        }

        /// <summary>按哈希字段数量统计缓存项，无需读取和反序列化所有值。</summary>
        public override long GetCount()
        {
            long count = 0;
            foreach (var key in EnumerateHashKeys())
            {
                count += _cacheDatabase.HashLength(key);
            }
            return count;
        }

        /// <summary>
        /// 设置对象。注意：过期时间对 HashSet 无效！
        /// </summary>
        /// <param name="key"></param>
        /// <param name="value"></param>
        /// <param name="isFullKey"></param>
        /// <param name="expiry"></param>
        public override void Set(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key) || value == null)
            {
                return;
            }

            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);

            var json = value.SerializeToCache();
            _cacheDatabase.HashSet(hashKeyAndField.Key, hashKeyAndField.Field, json);
        }

        /// <summary>按普通键或已带命名空间的完整键删除哈希字段。</summary>
        public override void RemoveFromCache(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);

            XYMessageQueue.OperateQueue();//延迟缓存立即生效
            _cacheDatabase.HashDelete(hashKeyAndField.Key, hashKeyAndField.Field);//删除项
        }

        /// <summary>
        /// 更新对象。注意：过期时间对 HashSet 无效！
        /// </summary>
        /// <param name="key"></param>
        /// <param name="value"></param>
        /// <param name="isFullKey"></param>
        /// <param name="expiry"></param>
        public override void Update(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            Set(key, value, expiry, isFullKey);
        }

        #endregion

        #region 异步方法

        /// <summary>
        /// 
        /// </summary>
        /// <param name="key"></param>
        /// <param name="isFullKey">是否已经是完整的Key</param>
        /// <returns></returns>
        public override async Task<bool> CheckExistedAsync(string key, bool isFullKey = false)
        {
            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);
            return await _cacheDatabase.HashExistsAsync(hashKeyAndField.Key, hashKeyAndField.Field).ConfigureAwait(false);
        }

        public override async Task<object> GetAsync(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return null!;
            }
            if (!await CheckExistedAsync(key, isFullKey).ConfigureAwait(false))
            {
                return null!;
            }
            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);
            var value = await _cacheDatabase.HashGetAsync(hashKeyAndField.Key, hashKeyAndField.Field).ConfigureAwait(false);
            if (value.HasValue)
            {
                return value.ToString().DeserializeFromCache();
            }
            return value;
        }

        public override async Task<T> GetAsync<T>(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return default!;
            }
            if (!await CheckExistedAsync(key, isFullKey).ConfigureAwait(false))
            {
                return default!;
            }
            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);
            var value = await _cacheDatabase.HashGetAsync(hashKeyAndField.Key, hashKeyAndField.Field).ConfigureAwait(false);
            if (value.HasValue)
            {
                return value.ToString().DeserializeFromCache<T>();
            }
            return default!;
        }

        /// <summary>异步读取当前命名空间的全部哈希字段，返回完整缓存键对应的值。</summary>
        public override async Task<IDictionary<string, object>> GetAllAsync()
        {
            var dic = new Dictionary<string, object>();
            await foreach (var key in EnumerateHashKeysAsync().ConfigureAwait(false))
            {
                AddEntries(dic, key, await _cacheDatabase.HashGetAllAsync(key).ConfigureAwait(false));
            }
            return dic;
        }

        /// <summary>异步统计当前命名空间下各哈希的字段数。</summary>
        public override async Task<long> GetCountAsync()
        {
            long count = 0;
            await foreach (var key in EnumerateHashKeysAsync().ConfigureAwait(false))
            {
                count += await _cacheDatabase.HashLengthAsync(key).ConfigureAwait(false);
            }
            return count;
        }

        /// <summary>
        /// 设置对象。注意：过期时间对 HashSet 无效！
        /// </summary>
        /// <param name="key"></param>
        /// <param name="value"></param>
        /// <param name="isFullKey"></param>
        /// <param name="expiry"></param>
        public override async Task SetAsync(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key) || value == null)
            {
                return;
            }
            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);
            var json = value.SerializeToCache();
            await _cacheDatabase.HashSetAsync(hashKeyAndField.Key, hashKeyAndField.Field, json).ConfigureAwait(false);
        }

        /// <summary>按普通键或已带命名空间的完整键异步删除哈希字段。</summary>
        public override async Task RemoveFromCacheAsync(string key, bool isFullKey = false)
        {
            if (string.IsNullOrEmpty(key))
            {
                return;
            }
            var hashKeyAndField = this.GetHashKeyAndField(key, isFullKey);
            XYMessageQueue.OperateQueue();//延迟缓存立即生效
            await _cacheDatabase.HashDeleteAsync(hashKeyAndField.Key, hashKeyAndField.Field).ConfigureAwait(false);//删除项
        }

        /// <summary>
        /// 更新对象。注意：过期时间对 HashSet 无效！
        /// </summary>
        /// <param name="key"></param>
        /// <param name="value"></param>
        /// <param name="isFullKey"></param>
        /// <param name="expiry"></param>
        public override async Task UpdateAsync(string key, object value, TimeSpan? expiry = null, bool isFullKey = false)
        {
            await SetAsync(key, value, expiry, isFullKey).ConfigureAwait(false);
        }

        #endregion

        #endregion
    }
}
