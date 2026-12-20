using Newtonsoft.Json;
using XY.CO2NET.Helpers;

namespace XY.CO2NETTests;

/// <summary>自定义 JSON 选项与 Unicode 编解码回归。</summary>
[TestClass]
public class SerializerHelperTests
{
    /// <summary>包含可空值、字段及已有条件序列化规则的样例。</summary>
    private sealed class Example
    {
        /// <summary>非匹配值即使为 null 也应服从全局空值选项。</summary>
        [JsonSetting.IgnoreValue("跳过")]
        public string? Name { get; set; }

        /// <summary>公开字段和属性共用忽略值规则。</summary>
        [JsonSetting.IgnoreValue(0)]
        public int Count = 0;

        /// <summary>保留对象原有的条件序列化规则。</summary>
        public string Hidden { get; set; } = "不输出";

        /// <summary>禁止输出 Hidden。</summary>
        public bool ShouldSerializeHidden() => false;
    }

    /// <summary>调用方只传全局开关时无需构造两个空列表。</summary>
    [TestMethod]
    public void OptionalListsDefaultToEmpty()
    {
        var json = JsonConvert.SerializeObject(new { Id = 1, Note = (string?)null }, new JsonSettingWrap(true));
        Assert.AreEqual("{\"Id\":1}", json);
    }

    /// <summary>字段、空属性和已有的 ShouldSerialize 可以配合使用。</summary>
    [TestMethod]
    public void IgnoreRulesRespectFieldsNullsAndExistingPredicates()
    {
        var sample = new Example();
        var json = SerializerHelper.GetJsonString(sample, new JsonSetting());
        Assert.AreEqual("{\"Name\":null}", json);

        sample.Name = "跳过";
        sample.Count = 2;
        var options = new JsonSetting(typesToIgnoreNull: new List<Type> { typeof(string) });
        Assert.AreEqual("{\"Count\":2}", SerializerHelper.GetJsonString(sample, options));
    }

    /// <summary>UTF-16 代理对必须按两个原始码元编码，保留表情和扩展汉字。</summary>
    [TestMethod]
    public void UnicodeSupplementaryCharactersRoundTrip()
    {
        const string input = "A中😀𠀀";
        var encoded = SerializerHelper.EncodeUnicode(input);
        Assert.AreEqual(@"\u0041\u4E2D\uD83D\uDE00\uD840\uDC00", encoded);
        Assert.AreEqual(input, SerializerHelper.DecodeUnicode(encoded));
    }
}
