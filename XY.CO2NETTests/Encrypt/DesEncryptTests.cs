namespace XY.Encrypt.Tests
{
    /// <summary>验证历史调用方依赖的接口仍可调用，并保留弃用提示。</summary>
    [TestClass]
    public class DesEncryptTests
    {
        /// <summary>保持旧方法签名和重复调用的行为，仅在此处允许引用已弃用的测试目标。</summary>
        [TestMethod]
        public void EncryptTest()
        {
#pragma warning disable CS0618
            Func<string, string> encrypt = DesEncrypt.Encrypt;
#pragma warning restore CS0618
            Assert.IsTrue(encrypt.Method.IsDefined(typeof(ObsoleteAttribute), inherit: false));
            Assert.AreEqual(encrypt("123"), encrypt("123"));
        }
    }
}
