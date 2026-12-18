using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using cn.felix.wowBot.Agent.Database;

namespace cn.felix.wowBot.DBMigrations;

public sealed record SqlMigrationCommand(string Sql, bool SuppressTransaction);

// 保留 EF 生成的命令边界；不能按分号切割存储过程或 SQLite 重建表脚本。
public sealed record MigrationPackage
{
    public int FormatVersion { get; init; } = 1;
    public required string Id { get; init; }
    public string? PreviousId { get; init; }
    public required string DatabaseType { get; init; }
    public required string ProductVersion { get; init; }
    public required string SnapshotCode { get; init; }
    public required List<SqlMigrationCommand> Commands { get; init; }
    public string Sha256 { get; init; } = "";
}

public static class MigrationStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string ProviderDirectory(string directory, DatabaseTypeEnum databaseType)
        => Path.Combine(directory, databaseType.ToString());

    public static string ComputeChecksum(MigrationPackage package)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(package with { Sha256 = "" }, JsonOptions))));

    public static IReadOnlyList<MigrationPackage> Load(string directory, DatabaseTypeEnum databaseType)
    {
        var providerDirectory = ProviderDirectory(directory, databaseType);
        if (!System.IO.Directory.Exists(providerDirectory)) return [];

        var packages = new List<MigrationPackage>();
        foreach (var path in System.IO.Directory.EnumerateFiles(providerDirectory, "*.migration.json"))
        {
            var package = JsonSerializer.Deserialize<MigrationPackage>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException($"迁移文件为空：{path}");
            if (package.FormatVersion != 1 || package.DatabaseType != databaseType.ToString()
                || !Regex.IsMatch(package.Id ?? "", @"^\d{17}_[A-Za-z][A-Za-z0-9_]{0,99}$")
                || Path.GetFileName(path) != package.Id + ".migration.json"
                || string.IsNullOrWhiteSpace(package.ProductVersion) || package.ProductVersion.Length > 32
                || string.IsNullOrWhiteSpace(package.SnapshotCode) || package.Commands is null
                || package.Commands.Any(c => c is null || string.IsNullOrWhiteSpace(c.Sql)))
            {
                throw new InvalidDataException($"迁移文件格式、文件名或数据库类型不正确：{path}");
            }
            if (!string.Equals(package.Sha256, ComputeChecksum(package), StringComparison.Ordinal))
                throw new InvalidDataException($"迁移文件校验失败，请恢复生成时的原始文件：{path}");
            packages.Add(package);
        }
        if (packages.Select(p => p.Id).Distinct(StringComparer.Ordinal).Count() != packages.Count)
            throw new InvalidDataException("存在重复的迁移版本。");

        return packages.OrderBy(p => p.Id, StringComparer.Ordinal).ToArray();
    }

    public static void ValidateCompleteChain(IReadOnlyList<MigrationPackage> packages)
    {
        string? previous = null;
        foreach (var package in packages)
        {
            if (package.PreviousId != previous)
                throw new InvalidDataException($"本地迁移链不完整：{package.Id} 需要前一版本 {package.PreviousId}。生成时须保留全部迁移文件。");
            previous = package.Id;
        }
    }

    public static string Save(string directory, DatabaseTypeEnum databaseType, MigrationPackage package)
    {
        var providerDirectory = ProviderDirectory(directory, databaseType);
        System.IO.Directory.CreateDirectory(providerDirectory);
        var path = Path.Combine(providerDirectory, package.Id + ".migration.json");
        var temporaryPath = path + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(
                package with { Sha256 = ComputeChecksum(package) }, JsonOptions), new UTF8Encoding(false));
            File.Move(temporaryPath, path, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
        return path;
    }
}