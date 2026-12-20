using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace XY.CO2NET.Threads
{
    /// <summary>
    /// 线程处理类
    /// </summary>
    public static class ThreadUtility
    {
        /// <summary>
        /// 异步线程容器
        /// </summary>
        public static Dictionary<string, Thread> AsynThreadCollection = new Dictionary<string, Thread>();//后台运行线程

        private static object AsynThreadCollectionLock = new object();

        /// <summary>
        /// 补齐默认队列线程，并启动预先登记且尚未启动的线程。重复注册时保留已有线程。
        /// </summary>
        public static void Register()
        {
            lock (AsynThreadCollectionLock)
            {
                const string queueName = "XYMessageQueue";
                if (!AsynThreadCollection.ContainsKey(queueName))
                {
                    var queue = new XYMessageQueueThreadUtility();
                    AsynThreadCollection.Add(queueName, new Thread(queue.Run) { Name = queueName });
                }

                foreach (var thread in AsynThreadCollection.Values.ToArray())
                {
                    if ((thread.ThreadState & ThreadState.Unstarted) == 0) continue;
                    thread.IsBackground = true;
                    thread.Start();
                }
            }
        }
    }
}
