using System;
using System.IO;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using XY.CO2NET.HttpUtility;

#if !net48
using System.Net.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
#endif

namespace XY.CO2NET.RegisterServices
{
    /// <summary>
    /// 快捷注册类，RegisterService 扩展类
    /// </summary>
    public static class RegisterServiceExtension
    {
#if !net48
        /// <summary>
        /// 是否已经进行过全局注册
        /// </summary>
        public static bool XYGlobalServicesRegistered { get; set; }

        /// <summary>
        /// 设置全局服务集合，绑定 XYSetting 并注册 XYHttpClient
        /// </summary>
        /// <param name="serviceCollection">IServiceCollection</param>
        /// <param name="configuration">IConfiguration</param>
        /// <returns>传入的服务集合。</returns>
        public static IServiceCollection AddXYGlobalServices(this IServiceCollection serviceCollection, IConfiguration configuration)
        {
            XYDI.GlobalServiceCollection = serviceCollection;
            var section = configuration.GetSection("XYSetting");
            serviceCollection.Configure<XYSetting>(section);
            // 缺省配置节时与 IOptions<XYSetting> 保持一致，避免覆盖为 null。
            Config.XYSetting = section.Get<XYSetting>() ?? new XYSetting();

            // .net core 3.0 HttpClient 文档参考：https://docs.microsoft.com/zh-cn/aspnet/core/fundamentals/http-requests?view=aspnetcore-3.0
            //配置 HttpClient，可使用 Head 自定义 Cookie
            serviceCollection.AddHttpClient<XYHttpClient>()
            .ConfigurePrimaryHttpMessageHandler((c) =>
            {
                var httpClientHandler = HttpClientHelper.GetHttpClientHandler(null, RequestUtility.XYHttpClientWebProxy, System.Net.DecompressionMethods.GZip);
                return httpClientHandler;
            });

            XYGlobalServicesRegistered = true;

            return serviceCollection;
        }

        /// <summary>
        /// 从证书文件加载客户端证书，并配置命名的 XYHttpClient
        /// </summary>
        /// <remarks>加载或注册过程中捕获的异常会交给 XYTrace 记录，然后返回原集合；返回集合不代表证书加载成功。</remarks>
        /// <param name="serviceCollection">IServiceCollection</param>
        /// <param name="certName">证书名称，必须全局唯一，并且确保在全局 HttpClientFactory 内唯一</param>
        /// <param name="certSecret">证书密码</param>
        /// <param name="certPath">证书物理路径；为 null、空字符串或文件不存在时跳过证书客户端配置。</param>
        /// <param name="checkValidationResult">是否设置 RequestUtility.CheckValidationResult 作为服务器证书验证回调。</param>
        /// <returns>传入的服务集合。</returns>
        public static IServiceCollection AddXYHttpClientWithCertificate(this IServiceCollection serviceCollection,
            string certName, string certSecret, string certPath, bool checkValidationResult = false)
        {
            //添加注册
            if (!string.IsNullOrEmpty(certPath))
            {
                if (File.Exists(certPath))
                {
                    try
                    {
#pragma warning disable SYSLIB0057
                        var cert = new X509Certificate2(certPath, certSecret, X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.MachineKeySet);
#pragma warning restore SYSLIB0057
                        return AddXYHttpClientWithCertificate(serviceCollection, certName, cert, checkValidationResult);
                    }
                    catch (Exception ex)
                    {
                        XY.CO2NET.Trace.XYTrace.SendCustomLog($"添加微信支付证书发生异常", $"certName:{certName},certPath:{certPath}");
                        XY.CO2NET.Trace.XYTrace.BaseExceptionLog(ex);
                        return serviceCollection;
                    }
                }
                else
                {
                    XY.CO2NET.Trace.XYTrace.SendCustomLog($"已设置微信支付证书，但无法找到文件", $"certName:{certName},certPath:{certPath}");
                    return serviceCollection;
                }
            }
            return serviceCollection;
        }

        /// <summary>
        /// 配置命名的 XYHttpClient，在创建消息处理器时添加客户端证书
        /// </summary>
        /// <param name="serviceCollection">IServiceCollection</param>
        /// <param name="certName">证书名称，必须全局唯一，并且确保在全局 HttpClientFactory 内唯一</param>
        /// <param name="cert">证书对象，也可以是 X509Certificate2</param>
        /// <param name="checkValidationResult">是否设置 RequestUtility.CheckValidationResult 作为服务器证书验证回调。</param>
        /// <returns>传入的服务集合。</returns>
        public static IServiceCollection AddXYHttpClientWithCertificate(this IServiceCollection serviceCollection,
            string certName, X509Certificate cert, bool checkValidationResult = false)
        {
            serviceCollection.AddHttpClient<XYHttpClient>(certName)
                         .ConfigurePrimaryHttpMessageHandler(() =>
                         {
                             var httpClientHandler = HttpClientHelper.GetHttpClientHandler(null, RequestUtility.XYHttpClientWebProxy, System.Net.DecompressionMethods.GZip);

                             httpClientHandler.ClientCertificates.Add(cert);

                             if (checkValidationResult)
                             {
                                 httpClientHandler.ServerCertificateCustomValidationCallback = new Func<HttpRequestMessage, X509Certificate2, X509Chain, SslPolicyErrors, bool>(RequestUtility.CheckValidationResult);
                             }

                             return httpClientHandler;
                         });

            //serviceCollection.ResetGlobalIServiceProvider();//重置 GlobalIServiceProvider
            return serviceCollection;
        }

        /// <summary>
        /// 添加作用于 XYHttpClient 的 WebProxy（需要在 AddXYGlobalServices 之前定义）
        /// </summary>
        /// <param name="serviceCollection"></param>
        /// <param name="host"></param>
        /// <param name="port"></param>
        /// <param name="username"></param>
        /// <param name="password"></param>
        /// <returns></returns>
        public static IServiceCollection AddXYHttpClientProxy(this IServiceCollection serviceCollection, string host, string port, string username, string password)
        {
            RequestUtility.SetHttpProxy(host, port, username, password);
            return serviceCollection;
        }
#endif
    }
}
