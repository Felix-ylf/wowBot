# wowBot

基于 **.NET 10 + WPF + Prism（DryIoc）+ Material Design in XAML + Serilog** 的《魔兽世界》工具库，目前提供无人值守钓鱼。按键抛竿，靠声音判定咬钩，按互动键收杆。不注入进程、不改内存、不读包。

仅适用于 **WoW 无限版本客户端**，不提供正式服、怀旧服或测试服等其他客户端的兼容支持。窗口检测使用 `Wow.exe` 进程名，该名称不能用于验证客户端版本；启动前请确认使用无限版本客户端。

## 运行

离线拍卖行新增「数据导入」页：选择 AuctionatorDT 的 SavedVariables 目录，读取并预览扫描文件，再通过登录后的 API 提交入库。导入成功后可在「市场查询」页查看对应批次；重复提交同一扫描不会重复写入。安装、数据范围及接口说明见 [拍卖行导入](docs/auction-import.md)。

在项目根目录执行：

```powershell
dotnet build .\wowBot.slnx -c Release
dotnet run --project .\src\app\wowBot.csproj -p:Platform=x64
```

要求：Windows、.NET 10 SDK / Windows 桌面运行时。游戏建议用窗口化或无边框窗口模式。

## 使用流程

1. **先录咬钩声音**：从工具库进入「无人值守钓鱼」的「音频校准」页 → 点「开始监听」→ 去游戏里正常钓一次，等水花响的那一刻按 **F10**。程序把最近 2 秒音频保存为 `%AppData%\wowBot\AutoFishing\autoFishing-bite-sample.wav` 并生成指纹。
2. 在「运行」页设置抛竿按键和收杆互动键（默认 F），与游戏内绑定保持一致。游戏需启用无需鼠标指向浮标的互动功能，并可开启自动拾取。
3. 按 **F8** 开始，**F9** 停止。程序按键抛竿后立即监听，检测到咬钩声就按一次互动键收杆。

程序全程只发送键盘输入，不移动或点击鼠标。

## 应用数据

```text
%APPDATA%\wowBot\
├─ settings.json                      # 全局设置：DisplayLanguage、DisplayTheme
├─ AutoFishing\                       # 无人值守钓鱼
│  ├─ settings.json                   # 按键、阈值、超时、数量限制
│  └─ autoFishing-bite-sample.wav     # 咬钩声音样本
└─ logs\                              # 程序日志
```

新增模块通过 `AppPaths.GetModuleDirectory("模块名")` 获取独立目录，在其中保存自己的配置和资源。目录名使用固定标识，不随界面语言切换。不迁移或备份旧版数据；根目录旧配置中的钓鱼参数和根目录旧音频样本不再读取，模块没有配置时使用内置默认参数。

## 界面与偏好

界面依据 `docs/design/` 中与 Figma 画板对应的完整交互设计实现。默认打开工具库，侧栏进入钓鱼工具，内部页签切换运行控制和音频校准。机器人品牌使用 RobotOutline，钓鱼功能使用 Fish。

- 「启动准备」读取真实游戏窗口、声音指纹和按键配置，不使用设计稿的示例就绪数据。未知按键、相同的抛竿/互动键以及占用 F8/F9/F10 的绑定不能启动。
- 运行时锁定钓鱼参数、初始化参数、停止监听和重新录样；F9 始终可以停止。返回工具库或切换页面会保留任务和音频状态。
- 「初始化参数」会从项目内的 `src/app/Configuration/fishing-parameters.json` 读取抛竿键、互动键、声音阈值、咬钩超时和收杆数量，重置并立即保存这五项；语言和主题不会改变。首次启动且没有现存配置时，也从该 JSON 读取钓鱼参数。
- 侧栏底部「设定」提供中文 / English 和明亮 / 暗色主题，立即应用并自动保存到现有 `settings.json` 的 `DisplayLanguage` / `DisplayTheme`。旧配置默认中文、暗色。
- 侧栏底部「设定」入口打开独立工作区页面，页面采用与钓鱼模块一致的面包屑和标题结构，不显示关闭按钮；支持 Escape 返回上一个工作区。主窗口支持拖动、调整尺寸、最小化和最大化，小窗口中的页面内容可以滚动，运行操作栏固定在底部。

## 工作原理

```text
按键抛竿 → 立即监听咬钩声 → 按互动键收杆 → 循环
```

音频采集在抛竿前启动，抛竿后立即重置本竿咬钩信号并等待。检测到声音匹配时，程序按一次互动键，等待拾取后开始下一竿；超时则重新抛竿。

**声音判定**：`AudioLoopback` 用 WASAPI Loopback 采集系统播放声音，`AudioFeatures` 提取频谱特征，`AudioBiteDetector` 与已录样本比对，并结合底噪门限判定咬钩。等待超时后自动重新抛竿。

## 音频页

- **开始监听 / 停止监听**：控制声音采集，可查看系统音量和与样本的实时相似度。
- **录制咬钩样本 F10**：把最近 2 秒保存为 `autoFishing-bite-sample.wav`，同时重建指纹。
- **数据目录**：从侧栏打开 `%AppData%\wowBot\`，可以播放样本核对录音。

## 常见问题

1. **音量条不动**：检查游戏是否静音，以及声音是否输出到系统默认播放设备。
2. **相似度上不去**：样本可能混入技能音、语音或音乐；关闭背景音乐后重新录制。
3. **漏收或乱收杆**：漏判时适当降低声音阈值；误判时提高阈值。
4. **按互动键没有收杆**：检查程序和游戏的按键绑定是否一致，并在游戏前台手动测试鼠标移开浮标后能否按互动键收杆。

## 目录

| 路径 | 说明 |
| --- | --- |
| `wowBot.slnx` | 解决方案 |
| `src/app/wowBot.csproj` | `net10.0-windows10.0.19041.0` + WPF + Prism.DryIoc + MaterialDesignThemes + NAudio + Serilog |
| `src/app/App.xaml(.cs)` | Prism 启动、模块目录、日志初始化与退出刷新 |
| `src/app/Bootstrapper.cs` | 服务注册与单例生命周期 |
| `src/app/MainWindow.xaml(.cs)` | 主窗口、导航区域与窗口热键关联 |
| `src/app/Views/` | 工具库、运行控制、音频校准与全局设定页面 |
| `src/app/Presentation/` | 即时翻译、显示偏好与语义主题颜色 |
| `src/app/ViewModels/` | Prism BindableBase、DelegateCommand 与页面导航 |
| `src/app/Modules/FishingModule.cs` | 钓鱼工作区的页面导航注册 |
| `src/app/Navigation/` | Region 和页面名称 |
| `src/app/Events/NotificationEvent.cs` | Prism EventAggregator 操作反馈 |
| `src/app/Themes/AppTheme.xaml` | Material Design 主题与应用样式 |
| `src/app/Services/BotSession.cs` | 页面共享的配置、日志、运行状态与音频操作 |
| `src/app/Models/BotSettings.cs` | 参数绑定与持久化配置 |
| `src/app/Services/Audio/` | 声音采集、特征、指纹比对和样本存取 |
| `src/app/Services/FishingBot.cs` | 钓鱼主循环与状态切换 |
| `src/app/Services/InputService.cs` | 键盘输入与按键名称转换 |
| `src/app/Services/WowWindowService.cs` | 游戏窗口、客户区和焦点管理 |
| `src/app/Services/GlobalHotkey.cs` | F8 / F9 / F10 全局热键 |
| `src/app/Services/WindowHotkeyService.cs` | 可注入的窗口热键服务 |
| `src/app/Services/SettingsStore.cs` | 注入 `ILogger<SettingsStore>` 的配置存储 |
| `src/app/Logging/AppLogging.cs` | Serilog 管道、文件滚动、异步写入与保留策略 |
| `src/app/Logging/FileLogFormatter.cs` | 可读文本、异常堆栈与 JSON 结构化属性 |
| `src/app/Logging/UiLogBuffer.cs` | 400 条限长的线程安全界面日志缓冲 |
| `src/app/Logging/` | Serilog 管道、结构化文本格式与界面日志缓冲 |
| `tests/WowBot.SmokeTests/` | Prism 启动、导航、绑定与生命周期集成检查 |

配置与声音样本位于 `%AppData%\wowBot\`。运行日志位于 `%AppData%\wowBot\logs\`，按天滚动并在超过 10 MB 后分卷，保留最多 60 个文件和最近 14 天的日志。

## MVVM 与扩展

- `App` 继承 `PrismApplication`，通过 DryIoc 创建主窗口，启动时加载 `FishingModule`。
- `MainWindowViewModel` 使用 `IRegionManager` 导航；运行页和音频页分别绑定自己的 ViewModel，按钮通过 `DelegateCommand` 调用操作。
- 工具库卡片、校准入口和返回按钮通过 `NavigateEvent` 同步主窗口导航，缓存三个页面，避免重复创建业务资源。显示偏好与所有页面的动态文本、主题画刷共享。
- `BotSession` 是单例，统一管理配置、日志、音频采集和运行状态。切换页面不会重建采集器或丢失状态，后台回调通过 Dispatcher 更新绑定属性。
- 窗口代码只处理窗口句柄、热键关联与日志滚动。操作反馈通过 Prism `EventAggregator` 发送到主窗口的 Snackbar。
- 业务服务通过 `ILogger<T>` 写入统一的 Serilog 管道。控制台级日志保留严重级别和异常完整堆栈；文件后台写入、支持大小分卷，并同步输出到 400 条限长的界面日志区。
- 日志内容保留结构化属性，便于按日志级别、服务分类和运行参数排查。音频实时诊断写为 Debug，只落文件，不持续占用界面。
- 新增页面时，在 `Views/`、`ViewModels/` 添加对应类型，在模块中调用 `RegisterForNavigation`，并添加页面名称和导航入口。新增独立功能模块时，实现 `IModule`，在 `App.ConfigureModuleCatalog` 中注册。
- 关闭程序时，停止计时器和任务，释放音频与热键，保存现有配置。

Prism 9 使用社区或商业授权，适用条件见 [Prism 授权说明](https://www.nuget.org/packages/Prism.DryIoc/9.0.537)。

## 集成检查

```powershell
dotnet run --project .\tests\WowBot.SmokeTests\WowBot.SmokeTests.csproj -c Release -p:Platform=x64
```

检查使用真实 Prism 容器、模块、WPF 页面、Serilog 文件目标与绑定，以及模拟任务、音频、热键和配置存储。覆盖分级、结构化字段、异常堆栈、按日和按大小分卷、保留清理、并发写入、退出刷新、反复导航、共享状态和后台界面日志；不采集实际音频、不向游戏发送按键、不注册系统热键，也不写入用户配置和声音样本。游戏内行为需要另行实测。

另覆盖工具库入口、真实缺样本状态、按键冲突、运行时参数与音频锁定、跨页运行、即时语言/主题切换及新旧配置序列化。设置环境变量 `WOWBOT_SCREENSHOT_DIR` 可在检查过程中导出 WPF 实际渲染截图，包含默认窗口、小窗口、中英文、明暗主题与运行中状态。

## 已知限制

- WASAPI Loopback 采集系统混音，游戏必须输出到当前默认播放设备。
- 背景音乐、语音、技能音效会影响声音判定，建议录音时关闭音乐。
- 收杆依赖游戏自身的互动功能及其有效范围，程序不会自动寻找浮标。

## 说明

自动化脚本可能违反《魔兽世界》用户协议（暴雪禁止第三方自动化），存在封号风险，请仅在私人服务器或自己的测试环境中使用。
