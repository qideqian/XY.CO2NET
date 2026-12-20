using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using System.Text.Json.Serialization;
using XY.AI.SemanticKernel;
using XY.AI.SemanticKernel.StructuredData;

namespace XY.AI.SemanticKernelTests;

[TestClass]
public sealed class AIStructuredDataExtractorTests
{
    private sealed class DemoDto
    {
        public string? Name { get; set; }
        public int Age { get; set; }
    }

    /// <summary>验证默认提示词与 JSON 字段映射一致的示例数据。</summary>
    private sealed class MappedDto
    {
        /// <summary>由模型返回的显示名称。</summary>
        [JsonPropertyName("display_name")]
        public string? Name { get; set; }

        /// <summary>仅在本地使用，不参与 JSON 映射。</summary>
        [JsonIgnore]
        public string? LocalNote { get; set; }
    }

    /// <summary>模拟聊天服务，仅返回预设消息并记录收到的对话。</summary>
    private sealed class FakeChatService : IChatCompletionService
    {
        private readonly string? _response;
        public ChatHistory? LastChatHistory { get; private set; }

        /// <summary>指定模拟服务返回的文本，允许无文本消息。</summary>
        public FakeChatService(string? response)
        {
            _response = response;
        }

        public IReadOnlyDictionary<string, object?> Attributes => new Dictionary<string, object?>();

        public Task<IReadOnlyList<ChatMessageContent>> GetChatMessageContentsAsync(
            ChatHistory chatHistory,
            PromptExecutionSettings? executionSettings = null,
            Kernel? kernel = null,
            CancellationToken cancellationToken = default)
        {
            LastChatHistory = chatHistory;

            IReadOnlyList<ChatMessageContent> result = new List<ChatMessageContent>
            {
                new ChatMessageContent(AuthorRole.Assistant, _response)
            };

            return Task.FromResult(result);
        }

        public IAsyncEnumerable<StreamingChatMessageContent> GetStreamingChatMessageContentsAsync(
            ChatHistory chatHistory,
            PromptExecutionSettings? executionSettings = null,
            Kernel? kernel = null,
            CancellationToken cancellationToken = default)
        {
            return AsyncEnumerable.Empty<StreamingChatMessageContent>();
        }
    }

    /// <summary>指定服务时只调用对应的具名服务，即使没有注册默认服务也可用。</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ExtractDataAsync_SelectsNamedService(bool registerDefault)
    {
        var services = new ServiceCollection();
        var defaultChat = new FakeChatService("{\"Name\":\"默认\"}");
        if (registerDefault)
        {
            services.AddSingleton<IChatCompletionService>(defaultChat);
        }
        services.AddKeyedSingleton<IChatCompletionService>("other", new FakeChatService("{\"Name\":\"指定\"}"));
        using var provider = services.BuildServiceProvider();
        var extractor = new AIStructuredDataExtractor(new Kernel(provider), Options.Create(new XYAIStructuredDataOptions()));

        var result = await extractor.ExtractDataAsync<DemoDto>("输入", new PromptExecutionSettings { ServiceId = "other" });

        Assert.AreEqual("指定", result?.Name);
        Assert.IsNull(defaultChat.LastChatHistory);
    }

    /// <summary>保留 Semantic Kernel 默认标识与未指定标识时的行为。</summary>
    [TestMethod]
    public async Task ExtractDataAsync_UsesDefaultServiceForDefaultId()
    {
        var kernel = BuildKernel(new FakeChatService("{\"Name\":\"默认\"}"));
        var extractor = new AIStructuredDataExtractor(kernel, Options.Create(new XYAIStructuredDataOptions()));

        var result = await extractor.ExtractDataAsync<DemoDto>("输入", "提取", new PromptExecutionSettings
        {
            ServiceId = PromptExecutionSettings.DefaultServiceId
        });

        Assert.AreEqual("默认", result?.Name);
    }

    /// <summary>拼写错误的具名服务不得意外调用默认模型。</summary>
    [TestMethod]
    public async Task ExtractDataAsync_RejectsUnknownServiceId()
    {
        var defaultChat = new FakeChatService("{}");
        var extractor = new AIStructuredDataExtractor(BuildKernel(defaultChat), Options.Create(new XYAIStructuredDataOptions()));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            extractor.ExtractDataAsync<DemoDto>("输入", new PromptExecutionSettings { ServiceId = "missing" }));
        Assert.IsNull(defaultChat.LastChatHistory);
    }

    /// <summary>空消息、空白文本、空代码块或显式 JSON 空值均无提取结果。</summary>
    [TestMethod]
    [DataRow((string?)null)]
    [DataRow("  \n")]
    [DataRow("```json\n\n```")]
    [DataRow("null")]
    public async Task ExtractDataAsync_ReturnsNullForEmptyContent(string? content)
    {
        var kernel = BuildKernel(new FakeChatService(content));
        var extractor = new AIStructuredDataExtractor(kernel, Options.Create(new XYAIStructuredDataOptions()));

        Assert.IsNull(await extractor.ExtractDataAsync<DemoDto>("输入"));
    }

    /// <summary>提示词使用反序列化字段名并跳过忽略字段，仍兼容数组首项响应。</summary>
    [TestMethod]
    public async Task ExtractDataAsync_UsesJsonPropertyNamesInDefaultPrompt()
    {
        var chat = new FakeChatService("[{\"display_name\":\"小明\"}]");
        var extractor = new AIStructuredDataExtractor(BuildKernel(chat), Options.Create(new XYAIStructuredDataOptions()));

        var result = await extractor.ExtractDataAsync<MappedDto>("输入");

        Assert.AreEqual("小明", result?.Name);
        var prompt = chat.LastChatHistory?.Last().Content;
        Assert.IsNotNull(prompt);
        StringAssert.Contains(prompt, "display_name (String)");
        Assert.IsFalse(prompt.Contains("LocalNote", StringComparison.Ordinal));
    }

    /// <summary>列表目标应要求 JSON 数组并描述元素字段，不应要求列表容量。</summary>
    [TestMethod]
    public async Task ExtractDataAsync_DescribesCollectionElementsInDefaultPrompt()
    {
        var chat = new FakeChatService("[{\"Name\":\"甲\"},{\"Name\":\"乙\"}]");
        var extractor = new AIStructuredDataExtractor(BuildKernel(chat), Options.Create(new XYAIStructuredDataOptions()));

        var result = await extractor.ExtractDataAsync<List<DemoDto>>("输入");

        Assert.AreEqual(2, result?.Count);
        var prompt = chat.LastChatHistory?.Last().Content;
        Assert.IsNotNull(prompt);
        StringAssert.Contains(prompt, "JSON 数组");
        StringAssert.Contains(prompt, "Name (String)");
        Assert.IsFalse(prompt.Contains("Capacity", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task ExtractDataAsync_UsesDefaultPrompt_AndParsesJson()
    {
        var fakeChatService = new FakeChatService("{\"Name\":\"Tom\",\"Age\":30}");
        var kernel = BuildKernel(fakeChatService);
        var extractor = new AIStructuredDataExtractor(kernel, Options.Create(new XYAIStructuredDataOptions()));

        var result = await extractor.ExtractDataAsync<DemoDto>("用户：Tom，年龄：30");

        Assert.IsNotNull(result);
        Assert.AreEqual("Tom", result.Name);
        Assert.AreEqual(30, result.Age);

        Assert.IsNotNull(fakeChatService.LastChatHistory);
        Assert.IsGreaterThanOrEqualTo(fakeChatService.LastChatHistory.Count, 2);
        Assert.AreEqual(AuthorRole.System, fakeChatService.LastChatHistory[0].Role);
        Assert.AreEqual(AuthorRole.User, fakeChatService.LastChatHistory[1].Role);
        StringAssert.Contains(fakeChatService.LastChatHistory[1].Content, "DemoDto");
        StringAssert.Contains(fakeChatService.LastChatHistory[1].Content, "Name (String)");
        StringAssert.Contains(fakeChatService.LastChatHistory[1].Content, "Age (Int32)");
    }

    [TestMethod]
    public async Task ExtractDataAsync_CleansMarkdownJsonFence()
    {
        var fakeChatService = new FakeChatService("```json\n{\"Name\":\"Alice\",\"Age\":18}\n```");
        var kernel = BuildKernel(fakeChatService);
        var extractor = new AIStructuredDataExtractor(kernel, Options.Create(new XYAIStructuredDataOptions()));

        var result = await extractor.ExtractDataAsync<DemoDto>("文本", "请提取用户信息");

        Assert.IsNotNull(result);
        Assert.AreEqual("Alice", result.Name);
        Assert.AreEqual(18, result.Age);
    }

    [TestMethod]
    public async Task ExtractDataAsync_ThrowsWhenJsonInvalid()
    {
        var fakeChatService = new FakeChatService("not-a-json");
        var kernel = BuildKernel(fakeChatService);
        var extractor = new AIStructuredDataExtractor(kernel, Options.Create(new XYAIStructuredDataOptions()));

        InvalidOperationException? ex = null;
        try
        {
            await extractor.ExtractDataAsync<DemoDto>("文本", "请提取用户信息");
            Assert.Fail("Expected InvalidOperationException was not thrown.");
        }
        catch (InvalidOperationException caught)
        {
            ex = caught;
        }

        Assert.IsNotNull(ex);
        StringAssert.Contains(ex.Message, "无法将 AI 响应反序列化为 DemoDto");
    }

    /// <summary>省略配置委托时仍可注册并解析服务。</summary>
    [TestMethod]
    public void AddXYAIStructuredDataExtractorWithOpenAI_RegistersServices_WhenValidParams()
    {
        var services = new ServiceCollection();

        services.AddXYAIStructuredDataExtractorWithOpenAI("gpt-4o-mini", "test-api-key");

        using var provider = services.BuildServiceProvider();
        var kernel = provider.GetService<Kernel>();
        var extractor = provider.GetService<IAIStructuredDataExtractor>();

        Assert.IsNotNull(kernel);
        Assert.IsNotNull(extractor);
    }

    /// <summary>两个注册入口都接受显式空委托，沿用默认的提取选项。</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Registration_NullConfigureKeepsDefaults(bool includeKernel)
    {
        var services = new ServiceCollection();
        if (includeKernel)
        {
            services.AddXYAIStructuredDataExtractorWithOpenAI("test-model", "test-api-key", configure: null);
        }
        else
        {
            services.AddXYAIStructuredDataExtractor(configure: null);
        }

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<XYAIStructuredDataOptions>>().Value;
        var defaults = new XYAIStructuredDataOptions();
        Assert.AreEqual(defaults.SystemPrompt, options.SystemPrompt);
        Assert.AreEqual(defaults.PropertyNameCaseInsensitive, options.PropertyNameCaseInsensitive);
    }

    /// <summary>新建的配置对象满足非空属性约定，仍可通过无参构造函数绑定配置。</summary>
    [TestMethod]
    public void OpenAIOptions_UnboundValuesAreEmptyStrings()
    {
        var options = new XYAIOpenAIOptions();
        Assert.AreEqual(string.Empty, options.ModelId);
        Assert.AreEqual(string.Empty, options.ApiKey);
    }

    /// <summary>无论缺少哪一项必填配置，注册时均应指出对应字段。</summary>
    [TestMethod]
    [DataRow(nameof(XYAIOpenAIOptions.ModelId))]
    [DataRow(nameof(XYAIOpenAIOptions.ApiKey))]
    public void AddXYAIStructuredDataExtractorWithOpenAI_Config_ThrowsWhenSettingMissing(string missing)
    {
        var data = new Dictionary<string, string?>
        {
            ["XYAIOpenAI:ModelId"] = "test-model",
            ["XYAIOpenAI:ApiKey"] = "test-api-key"
        };
        data.Remove($"XYAIOpenAI:{missing}");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(data).Build();
        var services = new ServiceCollection();

        var error = Assert.ThrowsExactly<InvalidOperationException>(() =>
            services.AddXYAIStructuredDataExtractorWithOpenAI(configuration));
        StringAssert.Contains(error.Message, missing);
    }

    private static Kernel BuildKernel(IChatCompletionService chatService)
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(chatService);
        return new Kernel(serviceCollection.BuildServiceProvider());
    }
}
