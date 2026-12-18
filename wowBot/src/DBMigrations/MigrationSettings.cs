using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using cn.felix.wowBot.Agent.Database;

namespace cn.felix.wowBot.DBMigrations;

public sealed class MigrationSettings : IDisposable
{
    public IConfigurationRoot Configuration { get; }
    public DatabaseTypeEnum DatabaseType { get; }
    public string MigrationDirectory { get; }
    public int CommandTimeoutSeconds { get; }
    public string ConfigPath { get; }

    public MigrationSettings(string? configPath)
    {
        ConfigPath = Path.GetFullPath(configPath ?? FindDefaultConfigPath());
        var baseDirectory = Path.GetDirectoryName(ConfigPath)!;
        Configuration = new ConfigurationBuilder().SetBasePath(baseDirectory)
            .AddJsonFile(Path.GetFileName(ConfigPath), optional: false, reloadOnChange: false).Build();
        var databaseType = Configuration[$"{DatabaseConfig.SectionName}:DatabaseType"];
        if (!Enum.TryParse<DatabaseTypeEnum>(databaseType, out var parsedType) || !Enum.IsDefined(parsedType))
            throw new InvalidDataException("DatabaseConfig.DatabaseType 必须是 Sqlite、SqlServer、MySql、PostgreSql 或 Oracle。");
        DatabaseType = parsedType;
        var config = new DatabaseConfig(Configuration);
        if (string.IsNullOrWhiteSpace(config.ConnectionString))
            throw new InvalidDataException("请在 appsettings.json 的 DatabaseConfig.ConnectionString 中填写数据库连接字符串。");

        // SQLite 文件路径以配置文件所在目录为基准，避免服务启动目录不同导致创建另一份数据库。
        if (DatabaseType == DatabaseTypeEnum.Sqlite)
        {
            var connection = new SqliteConnectionStringBuilder(config.ConnectionString);
            if (connection.DataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("迁移工具不接受 SQLite file: URI，请使用普通相对路径或绝对文件路径。");
            if (string.IsNullOrWhiteSpace(connection.DataSource) || connection.DataSource == ":memory:"
                || connection.Mode == SqliteOpenMode.Memory)
                throw new InvalidDataException("迁移必须使用持久化 SQLite 数据库文件。");
            if (!Path.IsPathRooted(connection.DataSource))
                connection.DataSource = Path.GetFullPath(Path.Combine(baseDirectory, connection.DataSource));
            Configuration[$"{DatabaseConfig.SectionName}:ConnectionString"] = connection.ToString();
        }

        MigrationDirectory = Path.GetFullPath(Path.Combine(baseDirectory, Configuration["MigrationConfig:Directory"] ?? "Migrations"));
        var timeout = Configuration["MigrationConfig:CommandTimeoutSeconds"] ?? "120";
        if (!int.TryParse(timeout, out var seconds) || seconds <= 0)
            throw new InvalidDataException("MigrationConfig.CommandTimeoutSeconds 必须是正整数。");
        CommandTimeoutSeconds = seconds;
    }

    public void Dispose() => (Configuration as IDisposable)?.Dispose();

    private static string FindDefaultConfigPath()
    {
        // 本地从 bin 启动时也使用项目配置，使迁移原文件保存在项目目录，编译后再复制到 bin。
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var projectPath = Path.Combine(directory.FullName, "DatabaseMigrations.csproj");
            var configPath = Path.Combine(directory.FullName, "appsettings.json");
            if (File.Exists(projectPath) && File.Exists(configPath)) return configPath;
        }

        // 服务器没有源项目时继续使用运行目录的配置；--config 始终可以显式指定配置文件。
        return File.Exists("appsettings.json")
            ? "appsettings.json"
            : Path.Combine(AppContext.BaseDirectory, "appsettings.json");
    }
}