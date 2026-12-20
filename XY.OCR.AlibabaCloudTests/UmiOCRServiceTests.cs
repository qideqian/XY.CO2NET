using Microsoft.Extensions.Options;
using XY.OCR.UmiOCR;

namespace XY.OCR.AlibabaCloudTests;

/// <summary>以本地消息处理器模拟完整文档流程，不连接 OCR 服务。</summary>
[TestClass]
public class UmiOCRServiceTests
{
    /// <summary>相同坐标不能跨页合并，下一页的页首也不能排到上一页的页尾之前。</summary>
    [TestMethod]
    public async Task RecognizePdfAsync_MergesEachPageSeparatelyAndAwaitsCleanup()
    {
        var cleanup = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deleting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new DocumentHandler
        {
            Delete = _ =>
            {
                deleting.SetResult();
                return cleanup.Task;
            }
        };
        using var client = new HttpClient(handler);
        var recognition = CreateService(client).RecognizePdfAsync([1]);

        await deleting.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreEqual(1, handler.DeleteCount);
        Assert.IsFalse(recognition.IsCompleted);
        using var response = new HttpResponseMessage();
        cleanup.SetResult(response);
        Assert.AreEqual($"甲 乙{Environment.NewLine}丙{Environment.NewLine}丁", await recognition);
        Assert.Throws<ObjectDisposedException>(() => response.StatusCode = System.Net.HttpStatusCode.OK);
    }

    /// <summary>轮询时取消也需要清理，清理请求失败不能掩盖原始的取消状态。</summary>
    [TestMethod]
    public async Task RecognizePdfAsync_CleansUpOnCancellationAndPreservesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        using var handler = new DocumentHandler
        {
            OnPoll = cancellation.Cancel,
            Delete = token =>
            {
                Assert.IsFalse(token.IsCancellationRequested);
                throw new HttpRequestException("清理失败");
            }
        };
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            CreateService(client).RecognizePdfAsync([1], cancellationToken: cancellation.Token));
        Assert.AreEqual(1, handler.DeleteCount);
    }

    /// <summary>负轮询间隔会导致无限等待或延迟参数异常，应在上传前拒绝。</summary>
    [TestMethod]
    public async Task RecognizePdfAsync_RejectsNegativePollingIntervalBeforeUpload()
    {
        using var handler = new DocumentHandler();
        using var client = new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(client, -1).RecognizePdfAsync([1]).WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.AreEqual(0, handler.UploadCount);
    }

    /// <summary>创建不需要真实轮询等待的测试服务。</summary>
    private static UmiOCRService CreateService(HttpClient client, int interval = 0) =>
        new(client, Options.Create(new XYUmiOCROptions
        {
            DocUrl = "https://ocr.invalid/api/doc/",
            PollingIntervalMilliseconds = interval,
            MaxPollingAttempts = 1
        }));

    /// <summary>模拟上传、轮询、下载和删除任务四个阶段。</summary>
    private sealed class DocumentHandler : HttpMessageHandler
    {
        public int UploadCount { get; private set; }
        public int DeleteCount { get; private set; }
        public Action? OnPoll { get; init; }
        public Func<CancellationToken, Task<HttpResponseMessage>> Delete { get; init; } =
            _ => Task.FromResult(new HttpResponseMessage());

        /// <summary>按路径返回固定响应，可单独控制取消时机和清理结果。</summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            switch (request.Method.Method, request.RequestUri!.AbsolutePath)
            {
                case ("POST", "/api/doc/upload"):
                    UploadCount++;
                    return Json("""{"data":{"task_id":"42"}}""");
                case ("GET", "/api/doc/result/42"):
                    OnPoll?.Invoke();
                    cancellationToken.ThrowIfCancellationRequested();
                    return Json("""{"data":{"status":"success"}}""");
                case ("GET", "/api/doc/download/42"):
                    return Json("""{"data":{"download_url":"https://ocr.invalid/result.json"}}""");
                case ("GET", "/result.json"):
                    return Json("""
                        {"pages":[
                          {"blocks":[{"bbox":[0,90],"text":"丙"},{"bbox":[0,5],"text":"甲"},{"bbox":[50,5],"text":"乙"}]},
                          {"blocks":[]},
                          {"blocks":[{"bbox":[0,5],"text":"丁"}]}
                        ]}
                        """);
                case ("DELETE", "/api/doc/task/42"):
                    DeleteCount++;
                    return Delete(cancellationToken);
                default:
                    throw new AssertFailedException($"意外的请求：{request.Method} {request.RequestUri}");
            }
        }

        /// <summary>返回模拟的 JSON 数据。</summary>
        private static Task<HttpResponseMessage> Json(string body) =>
            Task.FromResult(new HttpResponseMessage { Content = new StringContent(body) });
    }
}
