# XY.SMS

## 短信配置示例

```json
{
  "XYSmsSetting": {
    "Enabled": false,
    "SmsAccountCorpid": "SmsAccountCorpid",
    "SmsAccountName": "SmsAccountName",
    "SmsAccountPassword": "SmsAccountPassword",
    "SmsAccountSubNumber": "SmsAccountSubNumber",
    "SmsPlatformType": "Aliyun",
    "SignName": "SignName"
  }
}
```

## 阿里云短信提交结果

- 两套阿里云适配器均按 [SendSms 的业务码](https://help.aliyun.com/zh/sms/developer-reference/api-dysmsapi-2017-05-25-sendsms) 判断提交结果。仅 `Code=OK` 时返回 `SmsStatus.成功`，实际送达需另查回执。其他业务码返回 `SmsStatus.未知错误`，并保留服务端消息。
- `SaveToDatabaseCallback` 在取得提交结果后至多调用一次。回调抛出的异常会直接传给调用方。短信此时可能已被受理，重试前请先核对提交状态，避免重复发送。
