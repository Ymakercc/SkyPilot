# SkyPilot

Windows 个人桌面助手 · v0.2.0 第一阶段 · 原生 WPF 交互演示

本阶段提供悬浮控制条、任务面板、穿透标注和内置练习窗口。打开后直接演示设置按钮指引。内置写诗、搜索和语音为固定样例，均可离线使用。没有自动录音、截屏、访问外部网页或向其他应用发送键鼠输入。

![任务面板](docs/panel.png)

![悬浮条](docs/dock.png)

## 运行与体验

在 Windows 11 x64 上解压运行包并启动 SkyPilot.exe。自带 .NET 10 运行时，无需管理员权限。程序未做代码签名。

1. 点击练习页上有绿色标注的齿轮，验证字体大小能切换。拖动练习窗口，观察标注跟随。选择外部目标时只检查窗口是否仍然有效。
2. 点击「试写春诗」或「试搜 OpenAI」，再点击「开始演示」。先拒绝一次检查内容不变，再选择「仅本次允许」。
3. 在 4 秒模拟等待中收起面板，使用悬浮条暂停、继续或停止。暂停后可展开面板，选「改为指引」。继续会重新启动模拟请求。关闭目标窗口后任务失效，点击刷新可恢复练习页。
4. 在助手或练习窗口有焦点时快速按两次 Esc 停止。此版本不注册全局热键。悬浮条或面板的关闭按钮会退出程序。
5. 点击时钟查看当前会话最近十条历史，退出即清空。点击面板齿轮可单独测试 API。网络检测不发密钥，手动发起的真实模型测试会向 OpenAI 发送固定测试语句，可能产生费用。无需向聊天提交密钥。

## 源码构建

需要 Windows x64、.NET 10 SDK 和可交互桌面。打开 PowerShell，在仓库根目录执行以下命令。

~~~powershell
dotnet build tests/SkyPilot.Checks -c Release
dotnet run --project tests/SkyPilot.Checks -c Release --no-build
dotnet run --project src/SkyPilot -c Release
~~~

发布单文件和无界面启动自检使用以下命令。

~~~powershell
dotnet publish src/SkyPilot -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o artifacts/win-x64
$check = Start-Process -FilePath .\artifacts\win-x64\SkyPilot.exe -ArgumentList '--self-check' -WindowStyle Hidden -PassThru -Wait
$check.ExitCode
~~~

自检返回 0 表示多个窗口能够共同启动并关闭。本次在 Windows 11 x64、SDK 10.0.405 上 Release 编译零警告、零错误，41 项检查通过，单文件启动自检通过。测试使用模拟 HTTP、内置示例窗口与独立进程靶窗。Win32 命中验证确认点击落点属于下层窗口，未向用户桌面注入鼠标事件。

## 模块与边界

| 文件 | 职责 |
|---|---|
| MainWindow | 任务面板、状态同步、选择窗口及本地演示授权 |
| DockWindow | 独立悬浮条，在面板收起时仍能中断任务 |
| InkWindow | Win32 透明、禁激活、穿透命中，跟随练习页目标 |
| SampleWindow | 示例内容和可手动操作的设置按钮 |
| Session | 取消与版本校验，丢弃过期响应 |
| Windows | 目标枚举，当前使用句柄、进程号和标题复核 |
| ProbeWindow | 手动 API 检测，不参与模拟任务 |

首版尚未验证跨显示器混合 DPI 和全部系统缩放组合。当前外部窗口标题变化也会终止任务。真实控件识别、系统级紧急停止、独立浏览器、语音识别和模型调度属于后续阶段。不要把内置演示当作真实桌面自动化。

## 设计依据

- [技术方案与 Freefall 评估](docs/SkyPilot-源码评估与技术方案-v0.2.md)
- [原始开发计划](docs/Windows个人AI桌面助手-方案与开发计划.md)
- [离线交互原型](docs/SkyPilot-交互原型.html)
- [设计预览](docs/SkyPilot-界面预览.png)

源码以 Git 的 main 分支为准。云盘快照按提交号命名，不包含 .git、凭据、构建缓存或调研临时文件。
