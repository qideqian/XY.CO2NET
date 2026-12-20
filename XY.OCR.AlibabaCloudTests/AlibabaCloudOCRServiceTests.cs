using Microsoft.Extensions.Options;
using System.Reflection;
using XY.OCR.AlibabaCloud;

namespace XY.OCR.AlibabaCloudTests;

[TestClass]
public class AlibabaCloudOCRServiceTests
{
    [TestMethod]
    public void Ctor_ShouldThrow_WhenAccessKeyIdMissing()
    {
        var options = new XYAlibabaCloudOCROptions
        {
            AccessKeyId = string.Empty,
            AccessKeySecret = "secret",
            Endpoint = "ocr-api.cn-hangzhou.aliyuncs.com"
        };

        try
        {
            _ = new AlibabaCloudOCRService(Options.Create(options));
            Assert.Fail("Expected InvalidOperationException was not thrown.");
        }
        catch (InvalidOperationException)
        {
        }
    }

    [TestMethod]
    public void Ctor_ShouldThrow_WhenAccessKeySecretMissing()
    {
        var options = new XYAlibabaCloudOCROptions
        {
            AccessKeyId = "ak",
            AccessKeySecret = string.Empty,
            Endpoint = "ocr-api.cn-hangzhou.aliyuncs.com"
        };

        try
        {
            _ = new AlibabaCloudOCRService(Options.Create(options));
            Assert.Fail("Expected InvalidOperationException was not thrown.");
        }
        catch (InvalidOperationException)
        {
        }
    }

    [TestMethod]
    public void Ctor_ShouldThrow_WhenEndpointMissing()
    {
        var options = new XYAlibabaCloudOCROptions
        {
            AccessKeyId = "ak",
            AccessKeySecret = "secret",
            Endpoint = string.Empty
        };

        try
        {
            _ = new AlibabaCloudOCRService(Options.Create(options));
            Assert.Fail("Expected InvalidOperationException was not thrown.");
        }
        catch (InvalidOperationException)
        {
        }
    }

    [TestMethod]
    public async Task RecognizeGeneralAsync_ShouldThrow_WhenImageBytesEmpty()
    {
        var service = CreateService();

        try
        {
            await service.RecognizeGeneralAsync(Array.Empty<byte>());
            Assert.Fail("Expected ArgumentException was not thrown.");
        }
        catch (ArgumentException)
        {
        }
    }

    [TestMethod]
    public async Task RecognizeGeneralByUrlAsync_ShouldThrow_WhenImageUrlEmpty()
    {
        var service = CreateService();

        try
        {
            await service.RecognizeGeneralByUrlAsync(string.Empty);
            Assert.Fail("Expected ArgumentException was not thrown.");
        }
        catch (ArgumentException)
        {
        }
    }

    [TestMethod]
    public void ExtractText_ShouldReturnContent_WhenContentExists()
    {
        const string json = "{\"content\":\"hello world\"}";

        var result = InvokeExtractText(json);

        Assert.AreEqual("hello world", result);
    }

    [TestMethod]
    public void ExtractText_ShouldMergePrismWordsInfo_WhenContentMissing()
    {
        const string json = "{\"prism_wordsInfo\":[{\"word\":\"第一行\"},{\"word\":\"第二行\"}]}";

        var result = InvokeExtractText(json);

        Assert.AreEqual($"第一行{Environment.NewLine}第二行", result);
    }

    [TestMethod]
    public void ExtractText_ShouldReturnRawData_WhenJsonInvalid()
    {
        const string raw = "not-json";

        var result = InvokeExtractText(raw);

        Assert.AreEqual(raw, result);
    }

    /// <summary>数字等普通识别文本也可能是合法 JSON，应原样返回。</summary>
    [TestMethod]
    [DataRow("2026")]
    [DataRow("[]")]
    [DataRow("null")]
    public void ExtractText_ShouldPreserveNonObjectData(string data)
    {
        Assert.AreEqual(data, InvokeExtractText(data));
    }

    /// <summary>混合返回中只有有效词条参与拼接，无效元素不应导致整次识别失败。</summary>
    [TestMethod]
    public void ExtractText_ShouldKeepValidWords_WhenSomeEntriesAreMalformed()
    {
        const string json = """{"content":null,"prism_wordsInfo":[{"word":"甲"},null,{"word":2},{"word":"乙"}]}""";
        Assert.AreEqual($"甲{Environment.NewLine}乙", InvokeExtractText(json));
        Assert.AreEqual(string.Empty, InvokeExtractText("""{"content":null}"""));
    }

    private static AlibabaCloudOCRService CreateService()
    {
        var options = new XYAlibabaCloudOCROptions
        {
            AccessKeyId = "ak",
            AccessKeySecret = "secret",
            Endpoint = "ocr-api.cn-hangzhou.aliyuncs.com"
        };

        return new AlibabaCloudOCRService(Options.Create(options));
    }

    private static string InvokeExtractText(string data)
    {
        var method = typeof(AlibabaCloudOCRService).GetMethod(
            "ExtractText",
            BindingFlags.NonPublic | BindingFlags.Static);

        Assert.IsNotNull(method);

        var result = method.Invoke(null, new object[] { data }) as string;
        return result ?? string.Empty;
    }
}
