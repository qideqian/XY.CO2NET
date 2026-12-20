using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using XY.CO2NET.Trace;

namespace XY.CO2NET.MessageQueue
{
    /// <summary>
    /// 消息队列
    /// </summary>
    public class XYMessageQueue
    {
        /// <summary>
        /// 队列数据集合
        /// </summary>
        public static MessageQueueDictionary MessageQueueDictionary = new MessageQueueDictionary();

        /// <summary>
        /// 同步执行锁（注意：此处不使用并发锁，也不使用缓存策略中的本地锁，否则如果在外部锁中记录日志可能会引发死循环）
        /// </summary>
        private static object MessageQueueSyncLock = new object();

        /// <summary>
        /// 立即同步所有缓存执行锁（给OperateQueue()使用）
        /// </summary>
        private static object FlushCacheLock = new object();

        /// <summary>
        /// 生成Key
        /// </summary>
        /// <param name="name">队列应用名称，如“ContainerBag”</param>
        /// <param name="senderType">操作对象类型</param>
        /// <param name="identityKey">对象唯一标识Key</param>
        /// <param name="actionName">操作名称，如“UpdateContainerBag”</param>
        /// <returns></returns>
        public static string GenerateKey(string name, Type senderType, string identityKey, string actionName)
        {
            var key = string.Format("Name@{0}||Type@{1}||Key@{2}||ActionName@{3}",
                name, senderType, identityKey, actionName);
            return key;
        }

        /// <summary>
        /// 按入队时间执行任务，回调中再次请求处理时交由当前循环继续消费。
        /// </summary>
        public static void OperateQueue()
        {
            if (Monitor.IsEntered(FlushCacheLock)) return;
            lock (FlushCacheLock)
            {
                while (true)
                {
                    var entry = GetCurrentEntry();
                    var mqItem = entry.Value;
                    if (mqItem == null) return;
                    try
                    {
                        mqItem.Action(); //执行
                    }
                    catch (Exception ex)
                    {
                        XYTrace.Log($"OperationQueue列队操作失败，异常：{ex.Message}\r\n内部异常：{ex.InnerException}\r\n堆栈信息：{ex.StackTrace}");
                    }
                    finally
                    {
                        lock (MessageQueueSyncLock)
                        {
                            mqItem.Completed = true;
                            // 回调可能已移除旧项并重新入队，仅当键和值仍匹配时才删除。
                            ((ICollection<KeyValuePair<string, XYMessageQueueItem>>)MessageQueueDictionary).Remove(entry);
                        }
                    }
                }
            }
        }

        /// <summary>一次选出最早的键值对，避免分两次取键、取值之间队列发生变化。</summary>
        private static KeyValuePair<string, XYMessageQueueItem> GetCurrentEntry()
        {
            lock (MessageQueueSyncLock)
            {
                return MessageQueueDictionary.OrderBy(entry => entry.Value.AddTime).FirstOrDefault();
            }
        }

        /// <summary>
        /// 获取当前等待执行的Key
        /// </summary>
        /// <returns></returns>
        public string GetCurrentKey()
        {
            return GetCurrentEntry().Key;
        }

        /// <summary>
        /// 获取XYMessageQueueItem
        /// </summary>
        /// <param name="key"></param>
        /// <returns></returns>
        public XYMessageQueueItem GetItem(string key)
        {
            lock (MessageQueueSyncLock)
            {
                MessageQueueDictionary.TryGetValue(key, out var item);
                return item;
            }
        }

        /// <summary>
        /// 添加队列成员
        /// </summary>
        /// <param name="key"></param>
        /// <param name="action"></param>
        /// <returns>实际入队的任务。同一键尚未处理完时返回原任务，保留首次回调。</returns>
        public XYMessageQueueItem Add(string key, Action action)
        {
            lock (MessageQueueSyncLock)
            {
                return MessageQueueDictionary.GetOrAdd(key, k => new XYMessageQueueItem(k, action));
            }
        }

        /// <summary>
        /// 移除队列成员
        /// </summary>
        /// <param name="key">缓存键</param>
        /// <param name="value">移除信息的 value 对象</param>
        /// <returns>如果移除成功或key不存在则返回 true,否则返回 false</returns>
        public bool Remove(string key, out XYMessageQueueItem value)
        {
            lock (MessageQueueSyncLock)
            {
                if (MessageQueueDictionary.ContainsKey(key))
                {
                    return MessageQueueDictionary.TryRemove(key, out value);
                }
                else
                {
                    value = null;
                    return true;
                }
            }
        }

        /// <summary>
        /// 获得当前队列数量
        /// </summary>
        /// <returns></returns>
        public int GetCount()
        {
            lock (MessageQueueSyncLock)
            {
                return MessageQueueDictionary.Count;
            }
        }
    }
}
