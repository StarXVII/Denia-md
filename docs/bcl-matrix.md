# BCL 可用性矩阵（自动生成）

> 由 `DeniaMd.EditorTools.BclProbe` 于 2026-12-08 11:32:30 自动生成，请勿手工编辑。
> 运行环境：Unity 6000.3.28f1 / WindowsEditor / Windows 11  (10.0.26100)

| 能力 | 用途 | 必需 | 结果 | 细节 |
|---|---|---|---|---|
| GBK/GB18030 编码（CodePagesEncodingProvider） | 打开老的 GBK 编码 md 文档不乱码 | 是 | ✅ 可用 | Encoding.GetEncoding(936) = gb2312，解码测试 = "中文" |
| Windows DPAPI（ProtectedData） | BYOK 密钥保险库的 Windows 首选方案 | 是 | ✅ 可用 | 往返测试=通过，密文长度=246 |
| AES-256-GCM（AesGcm） | Linux 无 keyring 时的首选兜底加密 | 否 | ⚠️ 不可用（有替代） | 异常: PlatformNotSupportedException Operation is not supported on this platform. |
| AES-256-CBC + HMAC-SHA256（加密-再认证） | AesGcm 不可用时的兜底加密方案 | 是 | ✅ 可用 | AES-256-CBC 可用，HMAC-SHA256 标签 32 字节，密文 16 字节 |
| 文件监听（FileSystemWatcher / inotify） | 感知文档被外部编辑器修改 | 是 | ✅ 可用 | 3 秒内收到变更事件 |
| 环境变量与用户目录 | 校验三端路径解析依赖的变量是否齐全 | 是 | ✅ 可用 | HOME/USERPROFILE=C:\Users\TheStar \| APPDATA=C:\Users\TheStar\AppData\Roaming \| LOCALAPPDATA=C:\Users\TheStar\AppData\Local \| XDG_CONFIG_HOME=null \| XDG_CACHE_HOME=null |

## 结论与决策

**当前 `apiCompatibilityLevel`（.NET Standard 2.1）满足需求，无需切换。**

⚠️ AesGcm 不可用（Mono 下抛 PlatformNotSupported），**兜底加密改用 AES-256-CBC + HMAC-SHA256（加密-再认证）**，已实测可用。

## 备注

- 本探测全部通过反射实现，类型缺失不会导致编译失败。
- 换过 `apiCompatibilityLevel` 或升级 Unity 后需重新运行：`Unity.exe -batchmode -quit -executeMethod DeniaMd.EditorTools.BclProbe.Run`
