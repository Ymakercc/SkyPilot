# SkyPilot · 两个 Freefall 项目的源码评估与技术方案

**Yamiker 的 Windows 个人桌面助手　｜　评审版 0.2　｜　2026 年 12 月 18 日**

[打开离线交互原型](SkyPilot-交互原型.html)　·　[查看界面预览](SkyPilot-界面预览.png)　·　[对照原开发计划](Windows个人AI桌面助手-方案与开发计划.md)

## 1　先做选择

**建议保留 C# / WPF 和公开模型 API。** 第一项可直接取用的是 A 的 Python 语音分段，另一项是测试环境中的图片处理和变化评分。Windows 操作、权限和取消逻辑由我们的客户端统一掌握。B 的悬浮条和透明标注值得借鉴，首版不引入它的账号、会话和音视频传输实现。

这项建议修正了此前“优先复用整个 Freefall 核心”的判断。A 的 Windows 命令行入口[明确拒绝 Drive 模式](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/core/src/runner.rs#L63-L78)，其注释区分了模拟测试与真实 Windows 桌面验证。B 在 [README](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/README.md) 提醒用户，它依赖未公开的服务与已有的 Skydive 权限。两条路径都需要我们自行解决窗口授权、前台输入和停止验证。

| 备选 | 能立即获得什么 | 仍需解决什么 | 建议 |
|---|---|---|---|
| 整体接入 A 的 Rust 客户端与 Python 服务 | 协议、模型适配、预演、部分受限后台操作 | 新增 Rust 构建和服务生命周期，权限默认值不同，前台模式受限 | 可做独立对照试验，暂不作为主程序依赖 |
| 基于 B 改造 | Rust 控制条、绘图、会话、设备采集 | 需要重接公开模型接口，替换会话与授权，处理本地依赖补丁 | 采用交互和回归场景 |
| **WPF 主程序 + 小范围复用** | 沿用已有工程、取消机制、API 检测入口，直接测试两个 Python 叶子模块 | 自建受限的操作和读回流程 | **首版推荐。原有一个主程序和一个语音子进程即可起步** |

### 已确认的目标与尚待确认的取舍

用户需要 Windows 个人助手，采用本机执行、云端决策，能语音下令、看到操作、随时接管。交付标准仍是新文档写诗、独立浏览器搜索、圈出设置按钮、中断与异常恢复。此次交付为方案、源码评估与交互原型，WPF 开发保持暂停。

本次建议将指引、预演、执行作为三个明确状态。首版不开放通用后台控制、真实消息发送、付款删除、管理员窗口或持续全屏上传。历史只显示必要状态，可清空。未确定的事项包括真实模型权限、费用、中文口音与噪声、机器上的多屏和 DPI 组合，以及是否接受引入第三方模块。原型使用固定示例，不依赖任何账号。

## 2　核查范围与证据

| 代号 | 代码快照 | 本次检查边界 |
|---|---|---|
| A | [walidboulanouar/freefall · 6557f21](https://github.com/walidboulanouar/freefall/commit/6557f210e3569c6496ae322391da630d515460d6) | Python 感知、决策和服务端，Rust 共享客户端及 Windows 后端，协议与测试。独立运行两个纯计算模块 |
| B | [colonelpanic8/freefall · ced629c](https://github.com/colonelpanic8/freefall/commit/ced629ce8624a858a3a37a944342c1b269b18023) | Rust 控制条、标注、输入释放、屏幕坐标、会话测试和构建依赖。仅静态检查 |

本次通过 GitHub 连接器锁定提交并读取文件。下表的“直接”表示源码在对应运行环境中可原样调用。“适配”表示要改接口、移植或补权限检查。“参考”只采用行为和测试设计。没有安装两个项目，没有运行其完整客户端、接触账号凭据或验证其真实桌面性能。

### A　哪些实现适合 SkyPilot

| 组件与源码 | 代码证据 | 复用方式及边界 |
|---|---|---|
| [EnergyVAD](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/src/freefall/audio/vad.py#L41-L117) | 使用标准库对 PCM16 分块计算能量，带起始阈值、尾音保留和稳定噪声退出 | **直接候选**。放到现有 Python 语音子进程，在本地分段后交给 Faster-Whisper。它不能识别中文或判断“停止”的含义。按键按下先暂停，不等分段 |
| [ChangeGate 与图像助手](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/src/freefall/capture/gate.py#L11-L67) | Pillow 缩放和 JPEG 压缩，96×60 灰度缩略图均差，默认阈值 1.5，2 秒保留一帧 | **直接用于离线对照**。首版在线路径由 C# 处理授权区域，不把每帧传往语音进程。小控件变化会漏检，不能用作安全判断 |
| [协议定义](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/protocol/freefall-protocol.v1.json) · [契约测试](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/tests/test_protocol_spec.py#L68-L117) | JSON Schema 对消息类型、字段和负例有校验，还定义二进制媒体格式 | **直接作兼容性测试资料**。仅在实现 A 适配器时使用原协议，内部任务不必携带媒体协议。其默认采集范围与本项目不同 |
| [Win32 测试窗口](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/bin/fixture.rs#L1-L37) | 包含普通输入、密码框、按钮与可观测结果 | **可独立编译作为测试靶窗**。需要 Rust 工具链，未在此机编译。先给现有 WPF 测试窗增加等价用例，避免发布包带入 Rust |
| [目标发现](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/winlist.rs#L146-L242) · [隐私测试](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/core/src/privacy.rs#L365-L445) | 绑定进程启动时间，对 PID 复用、外来帧和无目标有测试 | **适配到 C#**。保留窗口句柄，加入进程创建时间、文档或标签页标识。程序名不能单独代表用户选中的窗口 |
| [控件读取](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/win/ax.rs#L108-L153) · [UIA 映射](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/uia.rs#L106-L190) | 读取密码标志失败时按敏感字段处理，子元素继承保护；按控件能力选择动作 | **移植规则**。优先读取按钮角色与名称，敏感值不出本机。截图要另做遮挡与拒绝，控件过滤不会清除像素 |
| [图像捕获](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/win/capture.rs#L133-L207) · [后端装配](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/lib.rs#L134-L149) | 依赖 D3D 帧池、监视器、私有目标与后端工厂 | **按行为重做**。WPF 使用窗口级 Windows Graphics Capture。拒绝授权或目标失效时不退回全屏 |
| [输入来源](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/hooks.rs#L1-L14) · [人工接管](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/core/src/safety.rs#L96-L123) · [释放动作](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/core/src/plan.rs#L157-L181) | 区分自身注入与用户输入，鼠标移动有时间阈值，保存未释放按键 | **移植并收紧**。关键输入立即暂停，移动阈值可调，双击 Esc 终止。需要在真实高刷鼠标上测误触 |
| [后台消息测试](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/background.rs#L164-L239) · [模式入口](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/core/src/runner.rs#L61-L78) | 后台模式要求绑定应用，组合键有限制。Drive 在入口被拒绝 | **不直接接入**。后台发送消息和前台输入的焦点语义不同；保留手动接管与显式窗口绑定 |
| [Responses 适配器](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/src/freefall/providers/openai_responses.py#L40-L105) · [相邻依赖](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/src/freefall/providers/_http.py#L3-L14) | 请求支持声明工具，流式分支主要产出文本增量、计量和错误。另依赖配置、脱敏及消息类型 | **参考错误分类与计量**。不能假定它能直接组装我们的结构化动作参数。C# 必须收齐并验证完整动作，半段输出一律不执行 |
| [命令派发](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/src/freefall/brain/loop.py#L1308-L1350) · [会话配置](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/src/freefall/server/session.py#L997-L1024) · [进程启动](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/clients/windows/src/brain.rs#L38-L62) | 决策、服务和执行器之间有专门的会话、凭据和模式约定 | **暂缓整体引入**。Python 只接收语音帧和转写请求，操作权限集中于 WPF。避免两个调度器同时派发输入 |

### B　交互与 Windows 边界

| 组件与源码 | 代码证据 | 复用决策 |
|---|---|---|
| [控制条尺寸](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/bar.rs#L57-L64) · [折叠布局](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/bar.rs#L3839-L3876) · [展开布局](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/bar.rs#L4198-L4238) | Rust / egui 以 340、480 和初始高度 48 为设计基准，控制条包含会话和扩展界面 | **参考信息层级**。WPF 重新实现控制条，不引入 egui。收起时仍显示任务状态和停止，长内容放进展开面板 |
| [穿透命中](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/overlay.rs#L1414-L1452) · [窗口样式](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/overlay.rs#L1613-L1618) | Win32 标注窗不激活、置顶、鼠标可穿透 | **移植 Win32 行为**。控制条与标注必须分窗，仅标注层穿透。网页原型只验证浏览器内的点击 |
| [显示器变化](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/overlay.rs#L41-L86) · [非主屏测试](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/backend/windows.rs#L1209-L1244) | 屏幕热插拔优先按设备名匹配，并有非主屏坐标测试 | **移植测试**。目标屏断开直接清除标注和暂停，禁止拿主屏位置继续点击 |
| [文字卡片](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/ink/card.rs#L96-L112) · [长文本与中日韩测试](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/ink.rs#L2298-L2360) | 对文字做缩放、边界约束和多语言渲染测试，依赖图形和排版库 | **参考**。WPF 用原生文字测量，优先避开目标，其次换行，再移至面板。测试中文和 150% 缩放 |
| [输入释放](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/backend/windows.rs#L582-L620) · [断连测试](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/session.rs#L2375-L2410) | 区分按键和按钮释放，测试批处理中断 | **迁移验收场景**。停止、断网、动作异常共用清理路径，验证无残留键、无重复写入 |
| [采集回退](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/backend/win_capture.rs#L1532-L1587) · [帧比较](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/frame.rs#L139-L161) | 包含桌面采集回退和帧内容比较 | **不接入首版**。显示器采集会扩大默认范围，仅借鉴恢复测试，禁止无提示更换捕获源 |
| [离线标注样例](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/src/demo.rs#L46-L77) · [本地依赖补丁](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/Cargo.toml#L96-L102) | 演示命令依赖该仓库的绘图和数据类型，完整构建还引用本地 WebRTC 依赖 | **重写示例**。仅使用自定义离线场景，跳过其登录、服务协议和本地自定义命令 |

**许可证。** [A 的 MIT 文本](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/LICENSE) 标注 Freefall contributors，[B 的 MIT 文本](https://github.com/colonelpanic8/freefall/blob/ced629ce8624a858a3a37a944342c1b269b18023/LICENSE) 标注 Ivan Malison。若引入源码或实质性片段，按 [MIT 文本](https://opensource.org/license/mit) 随源码和发布包保留各自版权及许可声明，并记录提交、路径、改动和依赖。服务访问权、模型权重和第三方素材需单独核实。本次交互原型为独立实现，没有内嵌两仓库代码或图片。

## 3　实际测试与证据强度

**已运行。** 在独立工作目录以 Python 3.13.2、Pillow 11.1.0 加载 A 的原始 vad.py 和 gate.py。未运行其安装脚本和完整服务。合成数据没有使用用户桌面或麦克风。

| 测试 | 输入或构造 | 实际结果 | 对设计的影响 |
|---|---|---|---|
| 短脉冲与静音 | 16 kHz PCM16，每块 20 ms，60 ms 高电平后静音 | 未触发语音开始 | 可初步抑制短促噪声，需继续测短中文词 |
| 分段延迟 | 300 ms 幅值 8500，再输入 600 ms 静音 | 0.10 秒开始，0.80 秒结束 | 约 500 ms 用于等待尾音。不能依赖整句识别来做紧急停止 |
| 稳定背景声 | 300 ms 幅值 8500 后改为 800 | 1.06 秒结束 | 保留噪声退出，真实风扇环境待测 |
| 上游测试 | [空帧](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/tests/test_vad_empty_frame.py) 和 [合成噪声](https://github.com/walidboulanouar/freefall/blob/6557f210e3569c6496ae322391da630d515460d6/tests/test_vad_noise_escape.py)，调整导入路径，排除依赖录音素材的一项 | 5/5 通过，覆盖空帧、风扇、静音、弱音与持续强音 | 只验证分段，未验证中文识别准确度 |
| 画面检测 | 1920×1080 白底，首次和重复帧后，0.4 秒时左上角变黑 20×20 | 差值 0.0479，小于 1.5，未保留 | 勾选框或小按钮可能变了。执行前重新读控件和目标局部，不能依赖全图差分 |
| 心跳与大变化 | 2.1 秒重送相同小变化，随后扩大黑块至 200×200 | 心跳保留但不判为变化，后续差值 4.8722，保留 | 心跳只更新本机缓存，不自动向云端发图 |

**尚未验证。** 未编译运行上游 Rust 客户端，没有实测 B 的延迟与鼠标穿透，没有评估中文录音、真实模型费用与真实应用的控制成功率。仓库自带测试的存在不等于本机执行通过。原有 Day 1 外部窗口测试中断后的状态待重新核验，本轮没有重启客户端开发。

## 4　SkyPilot 0.2 技术架构

~~~text
用户按键或语音 ── 本地语音子进程 ── 转写文本 ┐
用户直接输入 ────────────────────────────┤
                                      ▼
  WPF 悬浮条与面板 ↔ 任务状态机 ↔ 会话授权与取消版本
                       │
          授权窗口 ─→ 读取控件 / 必要时局部图像
                       ↓
          最少必要信息 ─→ 公开 Responses API
                       ↓
          单个完整动作提案 ─→ 本地策略与目标复核
                       ├─ 指引 → 穿透标注窗
                       ├─ 预演 → 步骤列表，禁止派发
                       └─ 执行 → UIA / Playwright → 读回 → 下一步
  停止或接管 ─→ 先关闭派发，作废旧授权，清理输入，再取消网络请求
~~~

### 现有工程如何接续

| 现有文件 | 继续使用 | 需变更的地方 |
|---|---|---|
| Session.cs | 版本号、取消令牌、结果送达前再次检查 | 现有版本号只保护字符串预览。执行需在每个动作发送前校验，在同一串行队列内记录发送与释放。暂停后重新观察，停止后不能继续 |
| Windows.cs | 可见窗口枚举、进程和句柄检查 | 目前标题全等会误伤记事本首次输入、网页跳转。标题变动触发重新识别，不能静默放行。加进程创建时间、控件根及文档或标签标识 |
| MainWindow.xaml 与后台代码 | 应用入口、选择目标、运行和暂停事件 | 拆成悬浮控制条、展开面板、不可聚焦标注窗。现有 120 ms 界面定时器不能充当唯一的停止或安全检查 |
| ProbeWindow.xaml.cs | 网络和固定测试文本检查 | 移到设置，仅手动检测。密钥只给网络适配器，禁止进入模型上下文、诊断日志和语音子进程 |
| SkyPilot.Checks | 迟到回复、取消、外部窗口用例 | 先复测外部窗口，再加抢焦点、标题变更、同 PID 不同文档、快捷键释放、目标屏断开、超时不重复输入 |

### 一次写入的接口边界

1. 选定记事本，新建的空白文档要和之前的已有文档区分。只将必要的控件角色和临时编号发给模型。系统窗口句柄、路径、密钥和原始录音不出本机。
2. 云端只提议动作，如 `insert_text`、目标 `edit_03`、正文和预期结果。会话编号、授权版本、目标身份、观察版本和动作编号均由本机绑定。模型无法自行生成有效授权。禁止执行任意脚本、命令和任意 URL。
3. 本机复核模式、当前授权、前台窗口、文档、焦点和可用性。一次只派发一个受限动作。写入前保存必要的内存快照，操作后优先读回实际内容。失败且不确定是否落地时先核对，仍不确定就交给用户。
4. 记事本优先 UI Automation，浏览器只使用独立 Playwright 上下文。后备键鼠仅针对已验证目标。[SendInput 有完整性级别限制](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput)，遇到高权限窗口直接退出该动作。
5. 暂停或接管先封闭派发入口，废弃在途动作并释放本程序按下的键鼠。恢复时重新观察。改口生成新任务版本。停止后撤销授权、清除标注并停止采集，保留已写入内容。

### 数据、成本和失败处理

- 默认不上传画面。控件不足时展示拟上传的局部预览、接收服务、用途与有效期。用户拒绝后退回控件模式，无法确定就停。禁止将局部权限扩成全屏。密码标识未知也按敏感处理。网页和文档中的文字没有授权能力。
- 语音按键触发，按下即暂停。可选停止词监听须有常驻状态提示。Python 语音进程无动作权限；创建进程时使用最小环境变量白名单。首版不常驻开放本地网络端口。
- 请求按支持情况设置 `store=false`，服务端处理以 [OpenAI 数据控制](https://developers.openai.com/api/docs/guides/your-data) 为准。统计只保留耗时、用量、状态、错误码和匿名动作编号。原型历史仅在内存中记录固定示例名称。
- 继承每任务 12 次模型请求、6 张局部图、90 秒执行时间的建议上限，任一触顶暂停。断网、限流或输出不全时不盲重试。先记录 10 次真实样本，分别计算首动作、完整任务、成功任务平均成本。尚无费用结论。

## 5　UI 原型与交互规范

![SkyPilot 桌面指引](SkyPilot-界面预览.png)

**体验顺序。** 打开 HTML 后点击左侧圈出的齿轮，观察标注是否挡住操作。接着点「试写春诗」和发送箭头，查看全部步骤。拒绝一次，再重试并授权，写入一行后暂停，选择「改口 · 只做指引」。最后选「试搜 OpenAI」，执行中模拟目标关闭或双击 Esc。右上角问号可以随时找到示例。

| 状态 | 需要看见 | 可操作与限制 |
|---|---|---|
| 常驻胶囊 | 当前状态、麦克风、任务中可用的停止按钮 | 拖动左侧把手，收起面板。任务运行时仍能暂停和停止 |
| 指引 | 目标、只读、可穿透高亮 | 点齿轮验证手动操作，独立隐藏标注，不触发代操作 |
| 预演 | 即将执行的任务、步骤数量、目标与影响 | 按需展开全部步骤。拒绝后不写入 |
| 确认 | 目标窗口、操作范围、授权期限 | 默认不授权，拒绝或仅本次允许。指引模式下提出写入要求只转到预演 |
| 执行与暂停 | 当前步骤、进度、暂停、停止、改口 | 暂停保留现场。模拟关闭目标后撤掉旧窗口，重选才能继续 |
| 语音 | 动态声波、模拟转写和取消 | 仅产生固定示例文字，用户可编辑后再发送 |
| 历史与设置 | 本页记录、清空、主题、标注偏好 | 不收集密钥。真实模型配置、图像授权预览和 OS 权限提示待正式客户端阶段 |

**布局交接。** 面板建议宽 394 DIP，小屏压至 360 DIP，圆角 25；控制条高约 56 DIP，宽度随状态变化。正文 14–15，主标题 18–19。字体优先 Segoe UI 与 Microsoft YaHei UI。深蓝面板、薄荷绿主操作、珊瑚红停止。除颜色外，操作同时展示文字、图标或可访问名称。原型中山湖壁纸和记事本只为演示，正式版直接覆盖用户自己的桌面。

**验证记录。** 在本机 Chrome 自动走通齿轮、隐藏标注、模拟转写、拒绝和再授权、暂停与恢复、失去目标、双击 Esc、切换主题、清空历史、折叠控制条、改口、写完四行诗和搜索结果。1360×820 可视检查，1280×720 和 1024×768 检查控制条不遮面板，390×844 检查无横向溢出。未观察到页面脚本错误或外部请求。屏幕遮挡、系统级 Esc、真实窗口焦点、麦克风和模型调用不在这些测试内。

## 6　修订后的开发顺序与验收

下表从方案和原型确认后重新计时，按一人全职估算。优先用受控测试窗口证明不会误操作，再接真实模型。原 Day 1 的工作保留，不把中断测试当作验收通过。

| 工作日 | 可交付结果 | 放行条件 |
|---|---|---|
| D1–2 | 复测旧工程，分离控制条、面板、标注窗，加入模拟事件源 | 暂停、目标关闭和旧回复用例全部通过。标注不抢焦点，控制条仍可点击 |
| D3–4 | 目标身份、输入接管、权限策略、空白记事本写入与读回 | 30 次中断后无新动作，焦点转移零误输。密码值与敏感图像零外发 |
| D5–6 | 公开模型单步决策、模拟错误、本地语音分段和按键暂停 | 10 次语音写诗至少 9 次完成，不改动已有文档。没有 API 时只验模拟链路，实际数据保持未测 |
| D7–8 | 独立浏览器搜索和三档缩放标注 | 10 次搜索至少 9 次正确。100%、125%、150% 缩放的 10 个指引样本至少 9 次落点正确，零代点击 |
| D9–10 | 授权裁剪、停词、错误恢复、费用统计与 Windows 运行包 | 拒绝图像、断网、控件移动、重复回包测试无越权。10 次停止词至少 9 次识别 |
| 预留 2–5 天 | DPI、多屏、语音依赖与系统兼容性修复 | 首动作中位数目标 ≤ 3 秒，第二次 Esc 至禁止新动作 P95 ≤ 150 ms，语音停止中位数 ≤ 1 秒。未达标项列明实测值 |

**本次需要评审的决定**是保留 WPF 为唯一执行端、优先采用 A 的语音分段、把画面门控限定为性能优化，并采用本原型的三种模式。若确认，下一步从已有外部窗口测试和标注分窗开始，暂不移植任何整套上游服务。
