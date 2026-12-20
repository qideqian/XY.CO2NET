using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using XY.CO2NET;
using XY.CO2NET.RegisterServices;
using XY.CO2NET.Threads;

namespace XY.CO2NETTests;

/// <summary>验证缺省配置和业务方预先注册后台线程时的初始化行为。</summary>
[TestClass, DoNotParallelize]
public class RegistrationTests
{
    /// <summary>省略配置节时，全局设置与选项实例均可正常使用。</summary>
    [TestMethod]
    public void MissingSettingsUseDefaults()
    {
        var original = Config.XYSetting;
        var services = XYDI.GlobalServiceCollection;
        var registered = RegisterServiceExtension.XYGlobalServicesRegistered;
        try
        {
            var configuration = new ConfigurationBuilder().Build();
            var collection = new ServiceCollection().AddXYGlobalServices(configuration);
            using var provider = collection.BuildServiceProvider();
            var settings = provider.GetRequiredService<IOptions<XYSetting>>().Value;

            Assert.IsNotNull(Config.XYSetting);
            Assert.AreEqual(settings.IsDebug, Config.IsDebug);
            Assert.AreEqual("DefaultCache", Config.DefaultCacheNamespace);
        }
        finally
        {
            Config.XYSetting = original;
            XYDI.GlobalServiceCollection = services;
            RegisterServiceExtension.XYGlobalServicesRegistered = registered;
        }
    }

    /// <summary>预先登记的线程只启动一次，保留同名队列线程，避免测试启动常驻轮询。</summary>
    [TestMethod]
    public void RegisterStartsPendingThreadsOnce()
    {
        var original = ThreadUtility.AsynThreadCollection;
        var count = 0;
        var queue = new Thread(() => Interlocked.Increment(ref count));
        var custom = new Thread(() => Interlocked.Increment(ref count));
        try
        {
            ThreadUtility.AsynThreadCollection = new Dictionary<string, Thread>
            {
                ["XYMessageQueue"] = queue,
                ["custom"] = custom
            };
            ThreadUtility.Register();
            Assert.IsTrue(queue.Join(2000));
            Assert.IsTrue(custom.Join(2000));
            ThreadUtility.Register();

            Assert.AreSame(queue, ThreadUtility.AsynThreadCollection["XYMessageQueue"]);
            Assert.AreEqual(2, count);
        }
        finally
        {
            ThreadUtility.AsynThreadCollection = original;
        }
    }
}
