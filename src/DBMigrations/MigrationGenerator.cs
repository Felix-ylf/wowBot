using System.Text;
using System.Text.RegularExpressions;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Design;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using cn.felix.wowBot.Agent.Database;

namespace cn.felix.wowBot.DBMigrations;

public sealed class MigrationGenerator(DatabaseAgent context, string directory, DatabaseTypeEnum databaseType)
{
    public string? Generate(string name)
    {
        if (!Regex.IsMatch(name, @"^[A-Za-z][A-Za-z0-9_]{0,99}$"))
            throw new ArgumentException("迁移名称须以英文字母开头，只含英文字母、数字或下划线，最多 100 个字符。");

        // 防止两个生成进程基于同一个快照产生分支。
        Directory.CreateDirectory(MigrationStore.ProviderDirectory(directory, databaseType));
        using var generationLock = new FileStream(
            Path.Combine(MigrationStore.ProviderDirectory(directory, databaseType), ".generation.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var packages = MigrationStore.Load(directory, databaseType);
        MigrationStore.ValidateCompleteChain(packages);
        var previous = packages.LastOrDefault();
        using var snapshotAssembly = previous is null ? null : new SnapshotAssembly(previous.SnapshotCode);
        var sourceModel = snapshotAssembly is null ? null : context.GetService<IModelRuntimeInitializer>()
            .Initialize(snapshotAssembly.Model, designTime: true);
        var targetModel = context.GetService<IDesignTimeModel>().Model;
        var operations = context.GetService<IMigrationsModelDiffer>().GetDifferences(
            sourceModel?.GetRelationalModel(), targetModel.GetRelationalModel());
        if (operations.Count == 0)
        {
            Console.WriteLine("模型和种子数据没有变化，无需生成迁移文件。");
            return null;
        }

        using var designServices = CreateDesignServices(context);
        var snapshotCode = designServices.GetRequiredService<IMigrationsCodeGeneratorSelector>().Select("C#")
            .GenerateSnapshot("DatabaseMigrations.Snapshots", typeof(DatabaseAgent), "DatabaseAgentSnapshot", targetModel);
        var commands = context.GetService<IMigrationsSqlGenerator>().Generate(operations, targetModel)
            .Select(c => new SqlMigrationCommand(c.CommandText, c.TransactionSuppressed)).ToList();
        var timestamp = DateTime.UtcNow;
        if (previous is not null)
        {
            var previousTimestamp = DateTime.ParseExact(previous.Id[..17], "yyyyMMddHHmmssfff",
                System.Globalization.CultureInfo.InvariantCulture);
            if (timestamp <= previousTimestamp) timestamp = previousTimestamp.AddMilliseconds(1);
        }
        var package = new MigrationPackage
        {
            Id = timestamp.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture) + "_" + name,
            PreviousId = previous?.Id,
            DatabaseType = databaseType.ToString(),
            ProductVersion = ProductInfo.GetVersion(),
            SnapshotCode = snapshotCode,
            Commands = commands
        };
        var path = MigrationStore.Save(directory, databaseType, package);
        Console.WriteLine($"已生成迁移：{path}");
        if (operations.Any(o => o.IsDestructiveChange))
            Console.WriteLine("此迁移包含可能删除数据的结构变更，请检查 Commands 中的 SQL 后再部署。");

        // SQL 副本供审查；执行器读取 JSON，保留每条命令的事务设置。
        var sqlPath = Path.Combine(Path.GetDirectoryName(path)!, package.Id + ".sql");
        var sql = new StringBuilder("-- SQL 审查副本；请用 DatabaseMigrations apply 执行同名 .migration.json。\n");
        var batchTerminator = context.GetService<ISqlGenerationHelper>().BatchTerminator;
        foreach (var command in commands)
        {
            sql.AppendLine($"-- SuppressTransaction: {command.SuppressTransaction}");
            sql.AppendLine(command.Sql).AppendLine(batchTerminator);
        }
        File.WriteAllText(sqlPath, sql.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"SQL 审查副本：{sqlPath}");
        return path;
    }

    private static ServiceProvider CreateDesignServices(DbContext context)
    {
        var services = new ServiceCollection();
        services.AddDbContextDesignTimeServices(context);
        var providerAssembly = Assembly.Load(new AssemblyName(context.GetService<IDatabaseProvider>().Name));
        var attribute = providerAssembly.GetCustomAttribute<DesignTimeProviderServicesAttribute>()
            ?? throw new InvalidOperationException("数据库提供程序没有设计时服务。");
        var type = providerAssembly.GetType(attribute.TypeName, throwOnError: true)!;
        ((IDesignTimeServices)Activator.CreateInstance(type)!).ConfigureDesignTimeServices(services);
        services.AddEntityFrameworkDesignTimeServices();
        return services.BuildServiceProvider();
    }

    // 只在生成时编译已保存的 EF 模型快照；执行迁移不需要编译器、SDK 或源项目。
    private sealed class SnapshotAssembly : IDisposable
    {
        private readonly AssemblyLoadContext loadContext = new("MigrationSnapshot-" + Guid.NewGuid(), isCollectible: true);
        public IModel Model { get; }

        public SnapshotAssembly(string source)
        {
            var referencePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string platformAssemblies)
                referencePaths.UnionWith(platformAssemblies.Split(Path.PathSeparator));
            // 发布目录包含所有提供程序；快照可能使用这些程序集中定义的扩展方法。
            referencePaths.UnionWith(Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"));
            referencePaths.UnionWith(AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => !a.IsDynamic && !string.IsNullOrEmpty(a.Location)).Select(a => a.Location));
            var references = referencePaths.Select(p => MetadataReference.CreateFromFile(p));
            var compilation = CSharpCompilation.Create("DatabaseSnapshot_" + Guid.NewGuid().ToString("N"),
                [CSharpSyntaxTree.ParseText(source)], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var stream = new MemoryStream();
            var result = compilation.Emit(stream);
            if (!result.Success)
                throw new InvalidDataException("无法读取上一版本的模型快照：" + string.Join(Environment.NewLine,
                    result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
            stream.Position = 0;
            var assembly = loadContext.LoadFromStream(stream);
            var snapshotType = assembly.GetTypes().Single(t => typeof(ModelSnapshot).IsAssignableFrom(t) && !t.IsAbstract);
            Model = ((ModelSnapshot)Activator.CreateInstance(snapshotType)!).Model;
        }

        public void Dispose() => loadContext.Unload();
    }
}