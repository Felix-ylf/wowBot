# 日志配置

Serilog 从程序所在目录的 `appsettings.json` 加载设置，再用
`appsettings.{环境名}.json` 覆盖同名配置。两个 JSON 文件都会复制到构建和发布目录。

环境名优先读取 `DOTNET_ENVIRONMENT`；未设置时，Debug 构建使用 `Development`，
Release 构建使用 `Production`。例如在 PowerShell 中设置：

```powershell
$env:DOTNET_ENVIRONMENT = "Development"
```

- `appsettings.json`：默认级别为 `Information`，配置界面输出、异步文件输出、
  格式、进程 ID、文件滚动和保留策略。
- `appsettings.Development.json`：将全局级别覆盖为 `Debug`。
  界面输出仍从 `Information` 开始；调试日志写入文件。
- 默认日志路径为 `%APPDATA%/wowBot/logs/wowbot-.log`，按天和 10 MiB 大小滚动，
  最多保留 60 个文件、14 天。
- 文件 `formatter.outputTemplate` 控制每行前缀，格式器继续附加全部结构化属性和异常。
- `UiLogBuffer.Instance` 供 JSON 和界面共用；删除 `WriteTo.Ui` 可关闭界面日志输出。

运行时修改 `MinimumLevel.Default` 会自动生效。修改输出目标、格式、保留策略等设置后，
需要重启应用。

配置绑定语法见 [Serilog.Settings.Configuration](https://github.com/serilog/serilog-settings-configuration)。
