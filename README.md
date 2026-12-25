# SkyPilot

Windows 个人桌面助手 · v0.3.0 第三阶段 · 本地中文语音与云端助手

内置练习页展示固定样例。单独选择「写入系统记事本」并确认正文后，助手会在 Windows 11 系统记事本中新建标签，按行插入纯文本并读回核对。记事本任务不录音、不截屏、不调用模型、不使用剪贴板，不主动保存文档。Windows 记事本本身可能恢复未保存的标签。

![任务面板](docs/panel.png)

![悬浮条](docs/dock.png)

## 用中文下达指令

1. 从云盘把 `SkyPilot-v0.3.0-win-x64.zip` 和 `SkyPilot-speech-base-v1.zip` 解压到同一个目录，合并 speech 文件夹。确认 SkyPilot.exe 旁边有 speech/worker.py、speech/python/python.exe 和 speech/model/model.bin。只使用键盘和模型时可省略语音包。
2. 点「中文语音 · 云端助手」，输入文字，或点「开始录音」。主面板和悬浮条的麦克风按钮也会开始真实录音。等「录音中」出现后说话。停顿约 1.3 秒或手动结束后开始识别，录音上限 20 秒。可导入 20 秒以内的单声道或双声道 PCM16 WAV，采样率为 8 至 96 kHz。
3. 在文本框核对转写。单纯听写可点「在本地预览原文」，不需要密钥。语音使用本机 CPU 运行 Faster-Whisper base，应用不保存麦克风录音，转写不会自动发送。
4. 使用云端前点右上角齿轮，填入 OpenAI API 密钥并点「应用到本次会话」。也可设置进程或当前 Windows 用户的 `OPENAI_API_KEY`。手动密钥优先，退出应用后不保留。「清除会话密钥」不会清除环境变量。默认模型为 `gpt-5.4-mini`，可改成账号有权使用且支持 Responses 结构化输出的模型。使用本机 10808 代理需勾选相应选项。
5. 例如说「请打开记事本，写一首关于春天的四行诗」。核对后点「发送文字至 OpenAI」，可能产生费用。请求包含当前文字和固定的任务说明，不附带其他窗口标题、截图、音频或历史。请勿输入口令等敏感内容。已发送的请求不能撤回，点击停止会丢弃结果。请求设为 `store=false`，服务端处理参见 [OpenAI 数据控制](https://developers.openai.com/api/docs/guides/your-data)。
6. 收到草稿后，点「预览记事本草稿」，核对正文，再点「允许本次写入」。选中其他应用时，须先选择系统记事本或练习窗口。模型不能指定目标、直接写入或运行命令。

![本地中文转写与模拟云端草稿](docs/assistant.png)

## 真实记事本写入

在 Windows 11 x64 上解压运行包并启动 SkyPilot.exe。自带 .NET 10 运行时，无需管理员权限。程序未做代码签名。

1. 在默认练习窗口下点击「写入系统记事本」。只有一个系统记事本窗口时会使用它，没有则尝试启动。存在多个窗口时请先刷新并选中对应的系统记事本。最小化窗口需手动还原。
2. 检查正文或替换成自己的内容。支持最多 12 行非空纯文本，总长不超过 512 个 UTF-16 代码单元，不能包含制表符或空白行。仅在完整预览面板点击「允许本次写入」后才开始。
3. 记事本切到前台后等待写入完成。每行间隔约一秒。移动鼠标或按键会暂停，点「核对并继续」时重新检查原标签、插入点及已有内容。任务无法确认目标或内容时停止，不重复写入。
4. 在写入或暂停期间可以连按两次 Esc（850 毫秒内），也可点悬浮条停止。停止不会撤销已完成的写入。Esc 采用桌面键状态轮询，极短按键或系统忙时可能漏检，按键仍传给前台应用。以停止后的状态提示为准。

![授权预览](docs/writing.png)

## 内置演示

1. 点击练习页上有绿色标注的齿轮，验证字体大小能切换。拖动练习窗口，观察标注跟随。选择外部目标时只检查窗口是否仍然有效。
2. 点击「试写春诗」或「试搜 OpenAI」，再点击「开始演示」。先拒绝一次检查内容不变，再选择「仅本次允许」。
3. 在 4 秒模拟等待中收起面板，使用悬浮条暂停、继续或停止。暂停后可展开面板，选「改为指引」。继续会重新启动模拟请求。关闭目标窗口后任务失效，点击刷新可恢复练习页。
4. 演示模式下在助手或练习窗口有焦点时快速按两次 Esc 停止。悬浮条或面板的关闭按钮会退出程序。
5. 点击时钟查看当前会话最近十条历史，退出即清空。点击面板齿轮可单独测试 API。网络检测不发密钥，手动发起的真实模型测试会向 OpenAI 发送固定测试语句，可能产生费用。无需向聊天提交密钥。

## 源码构建

需要 Windows x64、.NET 10 SDK 和可交互桌面。打开 PowerShell，在仓库根目录执行以下命令。

~~~powershell
dotnet build tests/SkyPilot.Checks -c Release
dotnet run --project tests/SkyPilot.Checks -c Release --no-build
dotnet run --project src/SkyPilot -c Release
~~~

发布自带 .NET 的主程序并执行无界面启动自检。发布时会复制 speech/worker.py。

~~~powershell
dotnet publish src/SkyPilot -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o artifacts/win-x64
$check = Start-Process -FilePath .\artifacts\win-x64\SkyPilot.exe -ArgumentList '--self-check' -WindowStyle Hidden -PassThru -Wait
$check.ExitCode
~~~

自检返回 0 表示多个窗口能共同启动并关闭。默认测试使用模拟 HTTP、模拟编辑器、内置练习窗口与独立进程靶窗。另有可选参数 `--notepad-live`，会在唯一已打开的系统记事本中新建真实测试标签并写四行诗，文档不保存。仅在愿意执行该操作时运行。

如需从源码准备语音包，可将现有语音包解压至发布目录，或在 Windows 上用 Python 3.13 x64 和 pip 运行下列脚本。脚本需要联网，会检查 Python 嵌入版及四个模型文件的 SHA-256。为避免覆盖现有语音包，需要全新的 python 和 model 目录。

~~~powershell
.\speech\setup.ps1 -AppDirectory .\artifacts\win-x64
.\artifacts\win-x64\speech\python\python.exe -I -B .\speech\test_worker.py
~~~

语音识别基于 [Faster-Whisper](https://github.com/SYSTRAN/faster-whisper) 和 [Systran 的 Whisper base 转换模型](https://huggingface.co/Systran/faster-whisper-base/tree/ebe41f70d5b6dfa9166e2c581c45c9c0cfc57b66)。模型许可见 [Whisper-LICENSE](speech/Whisper-LICENSE.txt)。语音分段为本项目自行实现。模型及运行环境不进入 Git。

## 模块与边界

| 文件 | 职责 |
|---|---|
| MainWindow | 任务面板、状态同步、选择窗口及本地演示授权 |
| DockWindow | 独立悬浮条，在面板收起时仍能中断任务 |
| InkWindow | Win32 透明、禁激活、穿透命中，跟随练习页目标 |
| SampleWindow | 示例内容和可手动操作的设置按钮 |
| Session | 取消与版本校验，丢弃过期响应 |
| Windows | 目标枚举，当前使用句柄、进程号和标题复核 |
| ProbeWindow | 手动 API 检测和会话设置 |
| Cloud | 构造单次 Responses 请求，校验答复类型和草稿内容 |
| MainWindow.Assistant | 录音、转写、用户发送、提示与预览 |
| LocalSpeech、speech/worker.py | 仅传递必要环境变量，按需启动本地语音识别，停止时回收进程 |
| MainWindow.Writing | 独立授权界面、悬浮条与任务状态同步 |
| WritingJob | 逐行写入、暂停与停止、读回校验 |
| NotepadEditor | UI Automation 新建标签与读取，RichEdit 控件定向插入 |

系统记事本目标绑定包含进程创建时间、窗口句柄、选中标签和编辑控件。读取正文前校验标签身份。仅支持带标签且具有相应控件的系统记事本。应用以最近输入时间及 Esc 状态判断接管，不记录按键内容。任务历史只显示类型、时间和状态。不能保证系统或外部程序不会记录应用活动。浏览器搜索仍为演示。未验证跨屏混合 DPI 和所有记事本版本。

## 设计依据

- [第三阶段验证与限制](docs/更新记录-v0.3.0.md)

- [技术方案与 Freefall 评估](docs/SkyPilot-源码评估与技术方案-v0.2.md)
- [原始开发计划](docs/Windows个人AI桌面助手-方案与开发计划.md)
- [离线交互原型](docs/SkyPilot-交互原型.html)
- [设计预览](docs/SkyPilot-界面预览.png)

源码以 Git 的 main 分支为准。云盘快照按提交号命名，不包含 .git、凭据、构建缓存或调研临时文件。
