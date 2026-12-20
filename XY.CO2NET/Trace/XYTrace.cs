using System;
using System.IO;
using XY.CO2NET.Cache;
using XY.CO2NET.Exceptions;
using XY.CO2NET.MessageQueue;

namespace XY.CO2NET.Trace
{
    /// <summary>
    /// XY.CO2NET 日志记录
    /// </summary>
    public class XYTrace
    {
        /// <summary>
        /// 统一日志锁名称
        /// </summary>
        const string LockName = "XYTraceLock";

        /// <summary>
        /// 记录BaseException日志时需要执行的任务
        /// </summary>
        public static Action<BaseException> OnBaseExceptionFunc;

        /// <summary>
        /// 日志写入尝试结束后执行的回调，不代表写入一定成功。
        /// </summary>
        public static Action OnLogFunc;

        /// <summary>
        /// 是否开放每次 APM 录入的记录，默认为关闭（当 XY.CO2ENT.APM 启用时有效）
        /// </summary>
        public static bool RecordAPMLog { get; set; } = false;

        /// <summary>
        /// 追加日志时如遇文件占用，是否间隔 100 毫秒重试打开，最多尝试 3 次。
        /// </summary>
        public static bool AutoUnlockLogFile { get; set; } = true;

        #region 私有方法

        /// <summary>保持原有回调类型，让队列在日志操作结束后再标记完成。</summary>
        protected static Action<string> _queue = WriteLog;

        /// <summary>将日志追加到当日文件。写日志自身失败时不能再向同一队列记录异常。</summary>
        private static void WriteLog(string logStr)
        {
            try
            {
                using var cacheLock = AcquireLogLock();
                var logDir = Path.Combine(Config.RootDictionaryPath, "App_Data", "XYTraceLog");
                Directory.CreateDirectory(logDir);
                var logFile = Path.Combine(logDir, $"XYTrace-{SystemTime.Now:yyyyMMdd}.log");
                using var stream = OpenLogFile(logFile);
                using var writer = new StreamWriter(stream);
                writer.Write(logStr);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"日志写入失败：{ex.Message}");
            }

            try
            {
                OnLogFunc?.Invoke();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"日志回调失败：{ex.Message}");
            }
        }

        /// <summary>沿用已配置的缓存锁。尚未配置本地缓存时由队列和文件独占写入协调。</summary>
        private static ICacheLock AcquireLogLock()
        {
            try
            {
                return CacheStrategyFactory.GetObjectCacheStrategyInstance().BeginCacheLock(LockName, "");
            }
            catch (CacheException)
            {
                return null;
            }
        }

        /// <summary>只重试打开文件，不重复写入已部分落盘的内容。</summary>
        private static FileStream OpenLogFile(string path)
        {
            var attempts = AutoUnlockLogFile ? 3 : 1;
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
                }
                catch (IOException) when (attempt < attempts)
                {
                    System.Threading.Thread.Sleep(100);
                }
            }
        }

        /// <summary>
        /// 结束日志记录
        /// 将待写入加入到队列
        /// </summary>
        protected static Action<XYTraceItem> _logEndActon = (traceItem) =>
        {
            var logStr = traceItem.GetFullLog();
            XYMessageQueue messageQueue = new XYMessageQueue();
            // 同一线程在相同时钟刻度内可能连续产生多条等长日志。
            var key = Guid.NewGuid().ToString("N");
            messageQueue.Add(key, () => _queue(logStr));
        };

        #endregion

        #region 日志记录

        /// <summary>
        /// 系统日志
        /// </summary>
        /// <param name="message">日志内容</param>
        public static void Log(string message)
        {
            SendCustomLog("系统日志", message);
        }

        /// <summary>
        /// 自定义日志
        /// </summary>
        /// <param name="typeName">日志类型</param>
        /// <param name="content">日志内容</param>
        public static void SendCustomLog(string typeName, string content)
        {
            if (!Config.IsDebug)
            {
                return;
            }

            using (var traceItem = new XYTraceItem(_logEndActon, typeName, content))
            {
                //traceItem.Log(content);
            }
        }

        /// <summary>
        /// API请求日志（接收结果）
        /// </summary>
        /// <param name="url"></param>
        /// <param name="returnText"></param>
        public static void SendApiLog(string url, string returnText)
        {
            if (!Config.IsDebug)
            {
                return;
            }

            using (var traceItem = new XYTraceItem(_logEndActon, "接口调用"))
            {
                traceItem.Log("URL：{0}", url);
                traceItem.Log("Result：\r\n{0}", returnText);
            }
        }

        /// <summary>
        /// API请求日志（Post发送消息）
        /// </summary>
        /// <param name="url"></param>
        /// <param name="data"></param>
        public static void SendApiPostDataLog(string url, string data)
        {
            if (!Config.IsDebug)
            {
                return;
            }

            using (var traceItem = new XYTraceItem(_logEndActon, "接口调用"))
            {
                traceItem.Log("URL：{0}", url);
                traceItem.Log("Post Data：\r\n{0}", data);
            }
        }

        #endregion

        #region BaseException

        /// <summary>
        /// BaseException 日志
        /// </summary>
        /// <param name="ex"></param>
        public static void BaseExceptionLog(Exception ex)
        {
            BaseExceptionLog(new BaseException(ex.Message, ex));
        }

        /// <summary>
        /// BaseException 日志
        /// </summary>
        /// <param name="ex"></param>
        public static void BaseExceptionLog(BaseException ex)
        {
            if (!Config.IsDebug)
            {
                return;
            }

            using (var traceItem = new XYTraceItem(_logEndActon, "BaseException"))
            {
                traceItem.Log(ex.GetType().Name);
                traceItem.Log("Message：{0}", ex.Message);
                traceItem.Log("StackTrace：{0}", ex.StackTrace);

                if (ex.InnerException != null)
                {
                    traceItem.Log("InnerException：{0}", ex.InnerException.Message);
                    traceItem.Log("InnerException.StackTrace：{0}", ex.InnerException.StackTrace);
                }

                if (OnBaseExceptionFunc != null)
                {
                    try
                    {
                        OnBaseExceptionFunc(ex);
                    }
                    catch
                    {
                    }
                }
            }
        }

        #endregion
    }
}
