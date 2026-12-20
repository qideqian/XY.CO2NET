# XY.CO2NET 兼容性检查与升级说明

## NuGet 依赖更新

以已发布的 `2.0.12` 为基线。七个包保留原有目标框架和公开方法签名，无需迁移业务数据。[该版本的 CI](https://github.com/qideqian/XY.CO2NET/actions/runs/50583254324) 在多目标构建中重复报告了 6 条 NU1902 和 18 条 NU1903。以下按实际引入依赖的框架列出变化。

| 使用场景 | 调整与原因 | 升级注意事项 |
| --- | --- | --- |
| 从源码构建 | 两个 OCR 项目移除 `Microsoft.SourceLink.GitHub 8.0.0`，使用 [SDK 内置的 Source Link](https://github.com/dotnet/sourcelink)。其依赖 `Microsoft.Build.Tasks.Git 8.0.0` 没有同系列补丁，原 SDK 10.0.204 内置版本也在[公告范围](https://github.com/advisories/GHSA-23fw-v26w-5fgq)内。 | [global.json](../global.json) 改用 [SDK 10.0.405](https://dotnet.microsoft.com/download/dotnet/10.0)，保留 `latestFeature`。只安装 10.0.204 的构建机需要更新 SDK。单纯引用 NuGet 包无需安装这套构建工具。 |
| 两个 OCR 包的 `netstandard2.0` | `System.Text.Json` 从 10.0.0 更新至 [10.0.16](https://www.nuget.org/packages/System.Text.Json/10.0.16)，同时满足[第一份公告](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)和[第二份公告](https://github.com/advisories/GHSA-mr7c-36pq-2g89)的 10.x 修复要求。 | OCR 的 `net6.0` 和 `net10.0` 继续使用框架提供的 JSON 实现。 |
| AI 包的 `netstandard2.0` 和 `net6.0` | Semantic Kernel 原来传递引入 `System.Text.Json 10.0.4`。在这两个框架显式声明 10.0.16 下限，让安装包的项目也能取得补丁。 | Semantic Kernel 仍为 1.74.0，`net10.0` 未增加 JSON 包依赖。 |

如果应用直接固定了更低版本，请同步检查 `System.Text.Json`、`System.Text.Encodings.Web`、`System.IO.Pipelines` 和 `Microsoft.Bcl.AsyncInterfaces` 的版本约束。使用锁文件的项目需重新还原并核对差异，避免 [NU1605 降级冲突](https://learn.microsoft.com/nuget/reference/errors-and-warnings/nu1605)。

使用 .NET 10 共享框架时，部署机需安装 [10.0.16 或后续 10.0 补丁](https://dotnet.microsoft.com/download/dotnet/10.0)。自包含应用应带上更新后的运行时重新发布。[.NET 6 已结束支持](https://dotnet.microsoft.com/platform/support/policy/dotnet-core)，本次保留其构建目标，建议另行规划宿主升级。

### 依赖更新的本地复验

- 使用 SDK 10.0.405，在直接和传递依赖审计开启的情况下完成强制还原、Release 全量构建和发布前检查。解决方案为 0 警告、0 错误，115 项测试通过。
- 与 2.0.12 对照，7 个包通过 API 兼容性检查，21 个目标程序集保留，两个 OCR 符号包中的 6 个 PDB 均保留源码映射。
- 从本地包安装后，在 .NET Framework 4.8、.NET 6 和 .NET 10 上验证了 AI 结构化提取与两种 OCR 的模拟响应。三种宿主实际加载的 `System.Text.Json` 均为 10.0.16。
- 独立的 .NET 6 示例同时引用 AI 和两个 OCR 包。升级后原有的两条 NU1903 消失。新旧版本均有相同的 26 条框架支持提示，包括 SDK 的 NETSDK1138 和 25 个依赖包的支持范围提示。

## 2.0.12 功能与编译调整

以下记录对照提交 `6ca4041`，覆盖七个类库的功能、并发行为、公开 API 和打包结果。

## 优先检查的调用点

| 使用场景 | 原来的问题与本轮处理 | 升级时要做什么 |
| --- | --- | --- |
| 阿里云短信 | 两个适配器曾把正常返回的业务失败也记为成功。现在按 [SendSms 返回码](https://help.aliyun.com/zh/sms/developer-reference/api-dysmsapi-2017-05-25-sendsms) 判断，只有 `OK` 表示提交成功。每次提交至多调用一次保存回调。 | 检查对 `SmsStatus.未知错误` 的处理。保存回调抛错会传给调用方，原请求可能已受理，重试前先核对回执，避免重复发送。余额查询 `GetLastCount` 仍未实现。 |
| AI 结构化提取 | 之前忽略显式 `ServiceId`。现在按注册名选择服务，未注册时抛 `InvalidOperationException`。空响应返回 `null`。默认提示词按 JSON 名称、忽略规则和集合元素生成。 | 核对服务名大小写，未指定时仍用默认服务。调用方要处理空结果。自行实现接口且开启可空检查时，将 `executionSettings` 标为 `PromptExecutionSettings?`。 |
| UmiOCR 文档 | 旧逻辑按纵坐标混排所有页。现在逐页合并，以系统换行符分隔非空页。识别结束或取消后等待清理任务。 | 核对多页结果快照。轮询间隔不能为负。清理使用独立的 2 秒取消令牌，可能延迟返回。 |
| 阿里云 OCR | 纯数字等合法 JSON 文本曾被当成对象读取。现在保留非对象原文，跳过异常词条，并释放请求流。 | 若下游依赖异常来识别空结果，请直接检查返回文本。 |
| MVC 校验 | `IsDateTime` 增加日历和时分秒范围检查，保留斜杠格式。`IsEnum` 遇到空值或不匹配的值类型时向 `ModelState` 写入错误。 | 避免提交不存在的日期。枚举传名称、枚举值或对应底层数值类型。字节长度提示已移除固定的汉字换算，依赖提示全文的测试需调整。 |

## 缓存、队列与通用工具

- **本地缓存**。首次使用前完成 `services.AddMemoryCache()` 和 `services.AddXYGlobalServices(configuration)`。缺少 `XYSetting` 节时使用默认值。缺少缓存服务时抛 `CacheException`，补齐注册后可以重试。索引读写同步，过期和被淘汰的键不再计入枚举或数量。`GetCount()` 需要遍历索引，复杂度为 O(n)。
- **本地锁**。手动解锁后再次释放旧句柄不会影响下一位持有者。异步等待不再阻塞调用线程。先检查 `LockSuccessful`，用完后释放，重新获取时创建新句柄。对已销毁的句柄再次加锁会抛 `ObjectDisposedException`。
- **Redis Hash**。`GetAll` 和 `GetCount` 同时处理普通键和分组键，跳过同库字符串，按字段数计数。同步与异步删除均遵守 `isFullKey`。沿用原键名与最后一个冒号的拆分方式，不需要清库。枚举及计数需扫描并检查类型，避免在高频请求中反复调用。Hash 的 `expiry` 参数仍不生效。
- **任务和计时器**。`WhenAllOrFirstException` 对空集合立即返回空数组，无失败且有取消时在全部结束后返回取消状态。`NeedOnlyOne` 遇到工厂同步抛错时会取消已启动的任务。防抖从第一次就计时，采用最后一次的委托和间隔。节流在执行前占位，抑制并发和重入。
- **队列和日志**。重复入队返回原任务，旧任务结束时不会误删同键新任务。回调重入由外层循环继续处理。后台注册会启动预登记且未启动的线程。内置日志在队列内完成文件写入尝试，调用 `OperateQueue()` 时需计入磁盘耗时。文件被占用时按 `AutoUnlockLogFile` 最多尝试打开三次，间隔 100 毫秒。日志回调不保证写入成功。
- **序列化**。可选的忽略名单默认为空集合。忽略值规则兼容字段、空属性和既有的 `ShouldSerialize`。Unicode 编码保留表情和扩展汉字的 UTF-16 代理对，已经变成替换字符的历史数据无法由此还原。

## 编译警告与调用兼容性

- 两个 AI 注册方法的可选委托 `configure` 已标注为可空，仍可省略或传入 `null`。新建 `XYAIOpenAIOptions` 时，`ModelId` 和 `ApiKey` 由默认 `null` 改为空字符串。依赖 `== null` 或 `??` 判断缺项的调用方请改用 `string.IsNullOrWhiteSpace`。配置注册仍会拒绝缺失项。
- `DesEncrypt.Encrypt` 保留弃用标记。兼容测试只在绑定旧方法的一行局部豁免 `CS0618`，并验证弃用标记仍然存在。类库及其他调用方的警告策略保持不变。

## 需要单独规划的潜在破坏性改动

以下方案本轮均未实施，升级当前修复无需执行这些迁移。

| 方案 | 不能直接切换的原因 | 实施前的准备 |
| --- | --- | --- |
| 把源码中的 `#if net48` 全量改成 `#if NET48` | SDK 实际定义大写符号。全量替换会改变 .NET Framework 下的公开类型，例如 `LocalObjectCache` 从 `IMemoryCache` 变为 `System.Web.Caching.Cache`，`XYHttpResponse.Result` 从 `HttpResponseMessage` 变为 `HttpWebResponse`。 | 保留现有成员，另增适配入口，单独验证缓存过期、HTTP 调用和旧二进制。若删除旧成员，按主版本发布。 |
| 改变 Redis Hash 布局或引入单字段过期 | 当前字段位置由完整键最后一个冒号决定。同一哈希包含多个字段，对整个哈希设置到期时间会影响其他业务键。 | 先确认服务器和客户端能力。需要换布局时使用新命名空间，验证双读、回填、回滚及无过期数据的清理方案。 |
| 移除全局静态配置、缓存单例及公开队列集合 | 现有宿主可直接读写静态成员，依赖初始化时机和进程级共享。直接改成按宿主注入会改变生命周期。 | 先增加实例化入口，明确由谁创建和释放服务，覆盖多宿主和后台任务退出测试，旧入口经过弃用期后再移除。 |
| 统一替换为现代目标框架 | 旧宿主可能无法装载新程序集。历史 `20.0.4` 消费者也不会自动切换到 `2.0.x`。 | 先盘点调用项目和依赖约束，保留旧框架构建，按项目验证。版本选择规则见[发布说明](../README.md#版本规则)。 |

## 2.0.12 功能与编译调整的复验范围

本轮使用 .NET SDK 10.0.204，对原提交与修复版传入同一个本地校验版本号。校验包没有上传。

| 项目 | 本次结果 |
| --- | --- |
| Release 构建与打包 | 7 个 NuGet 包、21 个目标框架程序集、2 个 OCR 符号包。启用 `-warnaserror` 并禁用增量构建后，0 个错误、0 个警告。 |
| 公开 API 及依赖 | 七个包均通过 SDK 严格基线校验和参数名检查，目标框架及包依赖清单一致。此检查不保证运行时行为完全相同。 |
| 旧调用程序 | 使用原版核心库编译，替换 DLL 后在 .NET Framework 4.8、.NET 6、.NET 10 运行通过。另由 .NET 6 加载 `netstandard2.0` 程序集。覆盖缓存初始化失败后恢复、并发初始化、缓存读写、日志和字符往返。 |
| 自动化测试 | 核心库及 MVC 共 76 项，AI 19 项，OCR 与短信 20 项，共 115 项通过，按实际执行框架分别计数。 |
| 单机 Redis | 27 项独立检查，原版 18 项失败，修复版全部通过。 |

在 Windows 上使用仓库 `global.json` 对应的 .NET 10 SDK。运行 `dotnet test XY.CO2NET.sln -c Release` 可检查核心库的 `net48`、`net10.0`，以及 MVC、AI、OCR 和短信的 `net10.0` 用例。完整打包步骤见[本地验证](../README.md#本地验证)。

Redis 另用独立的本机单实例检查普通键、分组键、字符串混存、完整键删除、特殊字符命名空间和分页枚举。该验证不覆盖集群和高负载场景。短信、模型及 OCR 使用本地模拟响应或解析样本，未实际发送短信、提交文档或调用模型。
