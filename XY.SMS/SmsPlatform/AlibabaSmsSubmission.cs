using System;
using System.Threading.Tasks;
using Tea;

namespace XY.SMS.SmsPlatform
{
    /// <summary>统一两套阿里云 SDK 的短信提交结果和回调语义。</summary>
    internal static class AlibabaSmsSubmission
    {
        /// <summary>
        /// 仅提交一次。业务码 OK 表示请求已受理，实际送达状态由回执确认。
        /// 回调异常直接交给调用方，避免把回调失败当作发送失败并重复执行回调。
        /// </summary>
        internal static Task<SmsResult> Submit(
            Func<(string? Code, string? Message)> send,
            Action<string>? callback,
            Action? onError = null)
        {
            SmsResult result;
            try
            {
                var (code, message) = send();
                result = new SmsResult
                {
                    SmsStatus = string.Equals(code, "OK", StringComparison.Ordinal)
                        ? SmsStatus.成功
                        : SmsStatus.未知错误,
                    MSG = message ?? code ?? string.Empty
                };
            }
            catch (Exception error)
            {
                onError?.Invoke();
                var message = error.Message;
                if (error is TeaException tea && tea.DataResult != null
                    && tea.DataResult.TryGetValue("Recommend", out var recommend) && recommend != null)
                {
                    message += $"\r\n\r\n诊断地址：{recommend}";
                }
                result = new SmsResult { SmsStatus = SmsStatus.未知错误, MSG = message };
            }

            callback?.Invoke(result.MSG);
            return Task.FromResult(result);
        }
    }
}
