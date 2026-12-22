using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.DBMigrations;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancellation.Cancel(); };

try
{
    var arguments = args.ToList();
    if (arguments.Contains("--help") || arguments.Contains("-h"))
    {
        Console.WriteLine("DatabaseMigrations [generate [迁移名称] | apply] [--config 配置文件路径]");
        Console.WriteLine("不传命令显示菜单。generate 生成结构和 HasData 种子数据迁移；apply 执行未应用的迁移。");
        return 0;
    }
    string? configPath = null;
    var configIndex = arguments.IndexOf("--config");
    if (configIndex >= 0)
    {
        if (configIndex == arguments.Count - 1) throw new ArgumentException("--config 后必须提供 JSON 配置文件路径。");
        configPath = arguments[configIndex + 1];
        arguments.RemoveRange(configIndex, 2);
    }
    if (arguments.Count > 2 || (arguments.Count > 0 && arguments[0] is not ("generate" or "apply" or "1" or "2"))
        || (arguments.Count == 2 && arguments[0] is not ("generate" or "1")))
        throw new ArgumentException("参数不正确。运行 DatabaseMigrations --help 查看用法。");

    using var settings = new MigrationSettings(configPath);
    Console.WriteLine($"配置文件：{settings.ConfigPath}");
    Console.WriteLine($"数据库类型：{settings.DatabaseType}");
    Console.WriteLine($"迁移目录：{MigrationStore.ProviderDirectory(settings.MigrationDirectory, settings.DatabaseType)}");

    async Task Execute(string command, string? name)
    {
        var services = new ServiceCollection().AddDatabase(settings.Configuration);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<DatabaseAgent>();
        context.Database.SetCommandTimeout(settings.CommandTimeoutSeconds);
        if (command is "1" or "generate")
            new MigrationGenerator(context, settings.MigrationDirectory, settings.DatabaseType).Generate(name ?? "UpdateDatabase");
        else
            await new MigrationRunner(context, settings.MigrationDirectory, settings.DatabaseType).ApplyAsync(cancellation.Token);
    }

    if (arguments.Count > 0)
    {
        await Execute(arguments[0], arguments.ElementAtOrDefault(1));
        return 0;
    }

    while (!cancellation.IsCancellationRequested)
    {
        Console.WriteLine("\n1. 生成迁移文件\n2. 执行迁移文件\n0. 退出");
        Console.Write("请选择：");
        var choice = Console.ReadLine()?.Trim();
        if (choice is null or "0") break;
        if (choice is not ("1" or "2"))
        {
            Console.WriteLine("请输入 1、2 或 0。");
            continue;
        }
        string? name = null;
        if (choice == "1")
        {
            Console.WriteLine("\n1. InitialCreate\n2. UpdateDatabase");
            Console.Write("请选择：");
            var code = Console.ReadLine()?.Trim();
            switch (code)
            {
                default:
                    name = "UpdateDatabase";
                    break;
                case "1":
                    name = "InitialCreate";
                    break;
            }
        }
        try { await Execute(choice, name); }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
        catch (Exception ex) { Console.Error.WriteLine($"操作失败：{ex.Message}"); }
    }
    return cancellation.IsCancellationRequested ? 130 : 0;
}
catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
{
    Console.Error.WriteLine("操作已取消。");
    return 130;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"操作失败：{ex.Message}");
    return 1;
}