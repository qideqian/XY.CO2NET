using System;
using System.Threading.Tasks;

namespace XY.SMS.SmsPlatform
{
    public class SmsPlatform_AlibabaCloud : SmsPlatform, ISmsPlatform
    {
        static String _accessKeyId = default!;//你的accessKeyId，参考本文档步骤2
        static String _accessKeySecret = default!;//你的accessKeySecret，参考本文档步骤2

        public SmsPlatform_AlibabaCloud(string accessKeyId, string accessKeySecret)
        {
            _accessKeyId = accessKeyId;
            _accessKeySecret = accessKeySecret;
        }

        /// <summary>阿里云短信服务端点，和 SDK 客户端配置一致。</summary>
        public override string SmsServiceAddress => "dysmsapi.aliyuncs.com";

        public override string GetLastCount()
        {
            throw new NotImplementedException();
        }

        /// <summary>提交模板短信，并按服务端返回的业务码通知调用方。</summary>
        public static Task<SmsResult> Send(string TemplateCode, string TemplateParam, string SignName, string PhoneNumbers, Action<string> SaveToDatabaseCallback)
        {
            AlibabaCloud.SDK.Dysmsapi20170525.Client client = CreateClient();
            AlibabaCloud.SDK.Dysmsapi20170525.Models.SendSmsRequest sendSmsRequest = new()
            {
                PhoneNumbers = PhoneNumbers,
                SignName = SignName,
                //必填:短信模板-可在短信控制台中找到，发送国际/港澳台消息时，请使用国际/港澳台短信模版
                TemplateCode = TemplateCode,
                //可选:模板中的变量替换JSON串,如模板内容为"亲爱的${name},您的验证码为${code}"时,此处的值为{"name":"用户名", "code":"验证码数字"}
                TemplateParam = TemplateParam
            };
            return AlibabaSmsSubmission.Submit(() =>
            {
                var body = client.SendSmsWithOptions(sendSmsRequest, new AlibabaCloud.TeaUtil.Models.RuntimeOptions())?.Body;
                return (body?.Code, body?.Message);
            }, SaveToDatabaseCallback);
        }

        public override Task<SmsResult> Send(string MSGContent, string SignName, string PhoneNumbers, Action<string> SaveToDatabaseCallback)
        {
            var _split = MSGContent.Split('#');
            if (_split.Length != 2) throw new Exception("参数错误，阿里云模版请使用“短信编码Code#短信参数”");
            return Send(MSGContent.Split('#')[0], MSGContent.Split('#')[1], SignName, PhoneNumbers, SaveToDatabaseCallback);
        }

        /// <term><b>Description:</b></term>
        /// <description>
        /// <para>使用凭据初始化账号Client</para>
        /// </description>
        /// 
        /// <returns>
        /// Client
        /// </returns>
        /// 
        /// <term><b>Exception:</b></term>
        /// Exception
        public static AlibabaCloud.SDK.Dysmsapi20170525.Client CreateClient()
        {
            // 工程代码建议使用更安全的无AK方式，凭据配置方式请参见：https://help.aliyun.com/document_detail/378671.html。
            Aliyun.Credentials.Client credential = new();
            AlibabaCloud.OpenApiClient.Models.Config config = new()
            {
                AccessKeyId = _accessKeyId,
                AccessKeySecret = _accessKeySecret,
                Credential = credential,
                // Endpoint 请参考 https://api.aliyun.com/product/Dysmsapi
                Endpoint = "dysmsapi.aliyuncs.com"
            };
            return new AlibabaCloud.SDK.Dysmsapi20170525.Client(config);
        }

        /// <summary>
        /// 发送短信（可选日志记录，Action<Action<string>>日志回调）
        /// </summary>
        public static Task<SmsResult> Send(string TemplateCode, string TemplateParam, string SignName, string PhoneNumbers, bool writeLog, Action<Action<string>> logAction, Action<string> SaveToDatabaseCallback)
        {
            var resultTask = Send(TemplateCode, TemplateParam, SignName, PhoneNumbers, SaveToDatabaseCallback);
            if (writeLog && logAction != null)
            {
                logAction((logExtra) =>
                {
                    var logContent = $"模板Code:{TemplateCode} 参数:{TemplateParam} 签名:{SignName} 手机号:{PhoneNumbers} 额外:{logExtra} 结果:{resultTask.Result.ToJson()}";
                    WriteSmsLog(logContent);
                });
            }
            return resultTask;
        }

        /// <summary>
        /// 发送短信（可选日志记录，直接传递日志内容）
        /// </summary>
        public static Task<SmsResult> Send(string TemplateCode, string TemplateParam, string SignName, string PhoneNumbers, bool writeLog, string logExtra, Action<string> SaveToDatabaseCallback)
        {
            var resultTask = Send(TemplateCode, TemplateParam, SignName, PhoneNumbers, SaveToDatabaseCallback);
            if (writeLog)
            {
                var logContent = $"模板Code:{TemplateCode} 参数:{TemplateParam} 签名:{SignName} 手机号:{PhoneNumbers} 额外:{logExtra} 结果:{resultTask.Result.ToJson()}";
                WriteSmsLog(logContent);
            }
            return resultTask;
        }
    }
}
