# HexParty for Windows

适用范围为国服海克斯大乱斗、简体中文、Windows x64。先看[玩家使用说明](../使用说明.md)。普通网页版可独立使用，无需构建桌面程序。

## 构建

准备 Windows、PowerShell 7.2 以上、Node.js 22 以上、.NET SDK 10.0.405。运行测试和桌面程序的电脑需要 [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) 与 [Visual C++ x64 运行库](https://learn.microsoft.com/zh-cn/cpp/windows/latest-supported-vc-redist)。详见 [ONNX Runtime 的 Windows 要求](https://onnxruntime.ai/docs/install/)。首次构建需要联网，完成后查询、文字识别和演示均可离线运行。正常游戏本身仍需联网。

从仓库根目录执行以下命令。

```powershell
pwsh -File tools/package-desktop.ps1
```

脚本会按 SHA-256 校验中文识别权重、字符表和 Riot 公共根证书，生成内嵌页面、只含编号和名称的词表以及程序图标，按锁文件恢复依赖并运行测试。下载失败可将相同字节的三个文件放在 `desktop/models/`，重跑命令。来源和校验值见 [prepare-desktop.ps1](../tools/prepare-desktop.ps1)。更新 SDK 或识别权重时，先核对来源和许可，再分别复验锁文件、字符表顺序、模型输出维度和识别结果。不要跳过校验。

本机构建输出为 `dist/HexParty-Desktop/HexParty.exe`，分享包为 `dist/HexParty-0.2.0-win-x64.zip`。压缩包仅含未签名的程序、备用单文件网页、使用说明和许可。解压运行，无需另装 .NET、Python、中文语言识别包或模型服务。单文件宿主首次启动时会将原生依赖解压到 .NET 的临时目录，WebView2 使用独立的隐私模式配置目录。建议系统盘保留充足空间。

## 一局的输入边界

| 场景 | 实现 | 无可用数据时 |
| --- | --- | --- |
| 选人 | 只读游戏流程、本人的格子、己方和可换英雄。不读未公开的敌方选择 | 可手动选人。只开启游戏进程时，仍可通过局内接口识别 |
| 对局 | 读取 [Live Client Data](https://developer.riotgames.com/docs/lol#live-client-data-api)。本人标识仅作瞬时匹配，界面只接收英雄、本人已有成装和匿名计数 | 本人匹配不唯一、模式未确认时，停止自动识别。只接受 KIWI、ARAM_MAYHEM 或本机客户端明确识别的海斗队列 |
| 画面 | 仅在本机接口确认对局、官方游戏进程与前台窗口匹配时，用系统屏幕复制功能读取三个狭窄标题区。标题位置按窗口高度计算 | 切出、黑屏、遮挡、界面布局不支持或任一标题不确定时撤下提示。改用手动页。客户端或窗口规则有变更时，重新复验 |
| 比较 | 两次完整、不同名、相同位置的三张候选才展示。画面相同后可短暂复用已核验编号，最多一秒。按左、中、右显示各自效果和理由 | 快捷键只在游戏前台注册，数字键组合只在有三张提示时注册。不会因关闭面板推测已选。快捷键占用时可在页面补录 |
| 结算 | 先核对开局时记录的对局编号、己方阵容、本人英雄和计数。优先读取本局结算，缺项时仅查询同一编号的战绩 | 已确认结束且无详情时使用最近快照。接口消失和胜负分开判断，连接中断没有结束信号时仅暂存。保留已有手填内容，允许同局结果补全 |

助手只向 `https://127.0.0.1` 发出固定路径的 GET 请求。游戏端使用 2999 端口。可选的 [League Client API](https://developer.riotgames.com/docs/lol#league-client-api) 连接通过运行中客户端目录的标准连接文件获得，核验进程与端口。本机连接验证随包的 [Riot 公共根证书](https://static.developer.riotgames.com/docs/lol/riotgames.pem)，不改系统证书、代理、安全软件、游戏文件或启动参数。所有客户端凭据只用于对应的回环请求，不写日志、不传入页面。客户端接口不受正式兼容性保证。

- `LocalClient.cs` 隔离本机连接。仅接受游戏详情、游戏流程、选人、结算和指定本局战绩。页面不能提供地址、令牌或路径。
- `GameReader.cs` 和 `GameSession.cs` 区分本人、两队、重连、临时快照和核验后的结算。没有账号名、原始响应或对局 ID 进入网页。
- `Vision.cs` 和 `CardReader.cs` 不写屏幕文件。PP-OCRv4 在 CPU 本地运行，关闭 ONNX Runtime 诊断事件。截图只在本次识别的内存中使用。
- `MainWindow.cs` 通过虚拟地址 `https://hexparty.invalid/` 直接提供内嵌页面，不启动 HTTP 服务器，禁止外部导航、下载和任意宿主对象访问。应用不发送分析事件，WebView2 系统组件的更新和诊断另受 Windows 设置控制。
- `bridge.js` 复用网页版规则。`Overlay.cs` 绘制独立、鼠标穿透且不请求焦点的窗口。无注入、无键鼠模拟、无自动选牌或购买功能。

## 验证与限制

发布脚本在生成压缩包前分别执行两组测试。开发时也可直接运行。

```powershell
pwsh -File tools/prepare-desktop.ps1
dotnet restore desktop --locked-mode
dotnet run --project desktop -c Release --no-restore -- --self-test
dotnet run --project desktop -c Release --no-restore -- --smoke-test
```

- `--self-test` 覆盖匿名投影、双方交换、同名、模式、重连、连续对局、缺人、错局、缺项、暂存与补全、窗口样式和文字识别。加 `--all-titles` 可遍历 238 个合成标题。追加本地样例图片路径时只输出匹配到的词表名，未识别的文字不打印。不要提交任何对局原图或真实响应。
- `--smoke-test` 使用独立离屏 WebView2 和虚构对局，检查选人、两队、已购装备、真实模型识别合成文字、重掷、快捷记录、断线恢复、战报、跨局隔离、匿名图片导出和页面请求。不会连接真实客户端。设置 `HEXPARTY_TEST_OUTPUT` 可将演示页面和浮窗预览写到指定测试目录。
- 已用公开样例的标题区域进行识别回放。详见 [NOTICE.md](../NOTICE.md)。回放、模拟数据和合成字体的结果不能推算实战准确率、帧率影响或国服兼容性。

### 国服实机待验项

在运营方允许的测试环境中确认本机接口实际字段、窗口模式和前台切换。检查选人换位、两边阵营、普通三选一及逐张重掷，不同屏幕缩放和游戏分辨率，切出后隐藏、断线重连、结束页停留与快速退出、连续两局。只记录匿名步骤、版本、分辨率和通过情况。不要提交截图、录屏、客户端连接文件、令牌或真实战绩。

本项目用于本机研究和验证，尚未完成 Riot 或国服运营方登记审核。请查看[官方产品政策](https://developer.riotgames.com/docs/lol#examples-of-unapproved-use-cases)与[许可和数据说明](../NOTICE.md)。公开源码不代表获准运营或保证账号安全。
