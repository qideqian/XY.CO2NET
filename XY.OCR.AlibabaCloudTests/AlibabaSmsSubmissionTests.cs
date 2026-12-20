using XY.SMS.SmsPlatform;

namespace XY.OCR.AlibabaCloudTests;

/// <summary>通过模拟 SDK 返回值验证两个短信适配器共用的提交逻辑，不发送真实短信。</summary>
[TestClass]
public class AlibabaSmsSubmissionTests
{
    /// <summary>仅有明确的业务成功码才能标记提交成功。</summary>
    [TestMethod]
    [DataRow("OK", SmsStatus.成功)]
    [DataRow("error", SmsStatus.未知错误)]
    [DataRow(null, SmsStatus.未知错误)]
    public async Task Submit_UsesBusinessCodeAndInvokesCallbackOnce(string? code, SmsStatus expected)
    {
        var callbacks = new List<string>();
        var result = await AlibabaSmsSubmission.Submit(() => (code, "服务端消息"), callbacks.Add);

        Assert.AreEqual(expected, result.SmsStatus);
        Assert.AreEqual("服务端消息", result.MSG);
        CollectionAssert.AreEqual(new[] { result.MSG }, callbacks);
    }

    /// <summary>SDK 异常仍保留错误消息并通知调用方一次。</summary>
    [TestMethod]
    public async Task Submit_ReturnsErrorWhenSdkThrows()
    {
        var callbacks = new List<string>();
        var result = await AlibabaSmsSubmission.Submit(() => throw new HttpRequestException("传输失败"), callbacks.Add);

        Assert.AreEqual(SmsStatus.未知错误, result.SmsStatus);
        Assert.AreEqual("传输失败", result.MSG);
        CollectionAssert.AreEqual(new[] { result.MSG }, callbacks);
    }

    /// <summary>调用方写入数据库失败时不触发二次通知，也不重发短信。</summary>
    [TestMethod]
    public async Task Submit_PropagatesCallbackFailureWithoutRetrying()
    {
        var attempts = 0;
        var callbacks = 0;
        var failure = new InvalidOperationException("回调写入失败");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AlibabaSmsSubmission.Submit(() =>
            {
                attempts++;
                return ("OK", "已受理");
            }, _ =>
            {
                callbacks++;
                throw failure;
            }));
        Assert.AreSame(failure, error);
        Assert.AreEqual(1, attempts);
        Assert.AreEqual(1, callbacks);
    }
}
