# XY.CO2NET（Core Library）

> 解决方案级说明已迁移至仓库根目录 `README.md`。

本 README 聚焦 `XY.CO2NET` 基础类库本身的使用方式。

> ### _本地缓存使用_
#### 缓存注册

默认策略使用本地缓存。宿主需引用 `Microsoft.Extensions.Caching.Memory` 或相应的共享框架，并在首次访问缓存前完成注册。当前构建的 `net48` 目标同样使用 `IMemoryCache`。

```csharp
using Microsoft.Extensions.DependencyInjection;
using XY.CO2NET.RegisterServices;

services.AddMemoryCache();
services.AddXYGlobalServices(configuration);
```

如果需要使用 Redis，引用扩展包后选择对应的策略。

```csharp
XY.CO2NET.Cache.Redis.Register.SetConfigurationOption(redisConfigurationString);
XY.CO2NET.Cache.Redis.Register.UseKeyValueRedisNow();
```
##### 基本使用
```csharp
var cache = XY.CO2NET.Cache.CacheStrategyFactory.GetObjectCacheStrategyInstance();
cache.Set("key", "示例");
var value = cache.Get<string>("key");
```
***

> 缓存锁的使用
```csharp
using (var handle = await cache.BeginCacheLockAsync("Key", "").ConfigureAwait(false))
{
    if (handle.LockSuccessful)
    {
        // 在此处理需要互斥的操作。
    }
}
```
***
> XYMessageQueue消息队列使用

`XYMessageQueue.OperateQueue()` 在当前线程处理队列。调用 `ThreadUtility.Register()` 可启动后台轮询。相同键按大小写不敏感的方式合并，返回首个待处理任务，便于查询完成状态。

```
XYMessageQueue messageQueue = new XYMessageQueue();
messageQueue.Add("key", () => action());
```
***
> 日志使用
```
XY.CO2NET.Trace.XYTrace.Log("MSG");
XY.CO2NET.Trace.XYTrace.SendCustomLog("业务", "MSG");
```
***
> 线程使用

将未启动的线程放入 `ThreadUtility.AsynThreadCollection` 后调用 `ThreadUtility.Register()`。同名的 `XYMessageQueue` 线程由调用方提供时会保留。已启动或已结束的线程不会重复启动。

> 各项初始化配置

net48模式下通过`RegisterService.Start(XYSetting xySetting)`注册

NET Core模式下通过`RegisterService.Start(XYSetting xySetting)`注册


> Http处理

1.HttpClient
2.Get
3.Post



> 配置文件的注册


***

# .NetCore下各项使用

+ 缓存在表数据查询中的应用

+ .NetCore下缓存应用，分布式缓存应用


## NuGet 自动发布

通过 PR 合并到 `master` 时，如果变更仅涉及任意目录的 `README.md` 或仓库根目录下的 `docs/`，工作流会跳过自动发布。只要包含其他文件的改动，工作流就会自动递增 `2.0.x` 补丁版本，在构建和测试通过后创建对应标签并发布全部 7 个 NuGet 包。无需手动创建或删除版本标签。

发布配置、密钥设置、本地验证和失败重试说明见[仓库发布文档](https://github.com/qideqian/XY.CO2NET#master-自动发布-nuget)。

## 安全扫描（gitleaks）

仓库根目录已提供 `.gitleaks.toml` 配置文件。

- 本地扫描：
```pwsh
gitleaks detect --source . --config .gitleaks.toml --redact --verbose

gitleaks detect --source . --config .gitleaks.toml --redact --verbose --report-format sarif --report-path .\gitleaks.sarif
```

- CI 扫描（发现泄露时返回非 0）：

```bash
gitleaks detect --source . --config .gitleaks.toml --redact --exit-code 1

