#if NET10_0
using Microsoft.AspNetCore.Mvc;

namespace XY.CO2NETTests;

/// <summary>通过真实控制器的 ModelState 验证链式校验行为。</summary>
[TestClass]
public class ValidatorTests
{
    /// <summary>仅提供 MVC 校验所需的控制器上下文。</summary>
    private sealed class TestController : ControllerBase { }

    /// <summary>空值或类型不匹配应返回校验错误，失败中断规则保持不变。</summary>
    [TestMethod]
    public void InvalidEnumValuesAddModelErrors()
    {
        var controller = new TestController();
        var result = controller.Validator((int?)null, "星期", "day").IsEnum(typeof(DayOfWeek), true);
        Assert.IsNull(result);
        Assert.AreEqual(1, controller.ModelState["day"]!.Errors.Count);

        var other = controller.Validator(1L, "星期", "other").IsEnum(typeof(DayOfWeek), false);
        Assert.IsFalse(other.IsValid);
        Assert.AreEqual(1, controller.ModelState["other"]!.Errors.Count);

        Assert.IsTrue(controller.Validator(1, "星期", "int").IsEnum(typeof(DayOfWeek), true).IsValid);
        Assert.IsTrue(controller.Validator("Monday", "星期", "text").IsEnum(typeof(DayOfWeek), true).IsValid);
    }

    /// <summary>保持原有年月日格式限制，同时验证日期和时分秒的实际范围。</summary>
    [DataTestMethod]
    [DataRow("2024/02/29 01:02:03", true)]
    [DataRow("2024/2/9 1:2:3", true)]
    [DataRow("2023/2/29 1:2:3", false)]
    [DataRow("2024/2/29 24:00:00", false)]
    [DataRow("2024-02-29 01:02:03", false)]
    public void DateValidationChecksCalendarAndClock(string text, bool valid)
    {
        var controller = new TestController();
        var result = controller.Validator(text, "日期", "date").IsDateTime(false);
        Assert.AreEqual(valid, result.IsValid);
        Assert.AreEqual(valid, controller.ModelState.IsValid);
    }
}
#endif
