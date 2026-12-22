using System.Transactions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using cn.felix.wowBot.Agent.Database;

namespace cn.felix.wowBot.DBMigrations;

/// <summary>执行已生成的迁移包，并使用 EF Core 的迁移历史、数据库锁和事务规则。</summary>
public sealed class MigrationRunner(DatabaseAgent context, string directory, DatabaseTypeEnum databaseType)
{
    public async Task ApplyAsync(CancellationToken cancellationToken = default)
    {
        // 先完整读取并校验文件，损坏的迁移包不会触发任何数据库操作。
        var packages = MigrationStore.Load(directory, databaseType);
        if (packages.Count == 0)
        {
            Console.WriteLine("迁移目录中没有可执行的迁移文件。");
            return;
        }

        if (context.Database.CurrentTransaction is not null || Transaction.Current is not null)
        {
            throw new InvalidOperationException("迁移必须使用独立的数据库连接，不能在外部事务中执行。");
        }

        var databaseCreator = context.GetService<IRelationalDatabaseCreator>();
        var connection = context.GetService<IRelationalConnection>();
        var history = context.GetService<IHistoryRepository>();
        var rawSqlBuilder = context.GetService<IRawSqlCommandBuilder>();
        var commandLogger = context.GetService<IRelationalCommandDiagnosticsLogger>();
        var executor = context.GetService<IMigrationCommandExecutor>();
        var state = new MigrationExecutionState();
        var completed = 0;

        try
        {
            if (!await databaseCreator.ExistsAsync(cancellationToken))
            {
                Console.WriteLine("数据库不存在，正在创建数据库。");
                await databaseCreator.CreateAsync(cancellationToken);
            }

            await connection.OpenAsync(cancellationToken);
            Console.WriteLine("正在获取数据库迁移锁……");

            // SQL Server / SQLite 等锁依赖连接或显式释放；PostgreSQL 锁依赖事务，
            // 必须等历史表创建完成并开始事务后才能获取。
            if (history.LockReleaseBehavior != LockReleaseBehavior.Transaction)
            {
                state.DatabaseLock = await history.AcquireDatabaseLockAsync(cancellationToken);
            }

            await history.CreateIfNotExistsAsync(cancellationToken);
            state.Transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            state.DatabaseLock = state.DatabaseLock is null
                ? await history.AcquireDatabaseLockAsync(cancellationToken)
                : await state.DatabaseLock.ReacquireIfNeededAsync(
                    connectionReopened: false,
                    transactionRestarted: true,
                    cancellationToken: cancellationToken);

            var applied = (await history.GetAppliedMigrationsAsync(cancellationToken))
                .OrderBy(row => row.MigrationId, StringComparer.Ordinal)
                .ToArray();
            var pending = ValidateSequence(packages, applied);

            var appliedIds = applied.Select(row => row.MigrationId).ToHashSet(StringComparer.Ordinal);
            foreach (var package in packages.Where(package => appliedIds.Contains(package.Id)))
            {
                Console.WriteLine($"跳过已执行的迁移：{package.Id}");
            }

            if (pending.Count == 0)
            {
                Console.WriteLine("没有待执行的迁移，数据库已包含目录中的全部迁移。");
                return;
            }

            Console.WriteLine($"迁移顺序检查通过，共 {pending.Count} 个待执行迁移。");
            foreach (var package in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // 前一个迁移提交后，PostgreSQL 等提供程序的事务锁已经释放。
                // 在下一份脚本执行前重新持有锁并检查数据库中的最新历史，避免
                // 另一个迁移进程在两次提交之间完成相同迁移后被重复执行。
                if (state.Transaction is null)
                {
                    state.Transaction = await context.Database.BeginTransactionAsync(cancellationToken);
                    state.DatabaseLock = state.DatabaseLock is null
                        ? await history.AcquireDatabaseLockAsync(cancellationToken)
                        : await state.DatabaseLock.ReacquireIfNeededAsync(
                            connectionReopened: false,
                            transactionRestarted: true,
                            cancellationToken: cancellationToken);
                }

                var latestApplied = (await history.GetAppliedMigrationsAsync(cancellationToken))
                    .OrderBy(row => row.MigrationId, StringComparer.Ordinal)
                    .ToArray();
                var latestPending = ValidateSequence(packages, latestApplied);
                if (latestApplied.Any(row => string.Equals(row.MigrationId, package.Id, StringComparison.Ordinal)))
                {
                    Console.WriteLine($"跳过其他进程已执行的迁移：{package.Id}");
                    continue;
                }

                if (latestPending.FirstOrDefault()?.Id != package.Id)
                {
                    throw new InvalidOperationException($"迁移历史已发生变化，{package.Id} 已不是下一个迁移。请重新运行程序。");
                }

                state.CurrentMigrationId = package.Id;
                state.LastCommittedCommandIndex = 0;

                var commands = package.Commands
                    .Select(command => new MigrationCommand(
                        rawSqlBuilder.Build(command.Sql), context, commandLogger, command.SuppressTransaction))
                    .ToList();

                // 普通迁移命令与历史记录在同一事务中提交。需要禁止事务的 SQL
                // 由 EF 的命令执行器在相应事务边界执行，不会被强行包入事务。
                commands.Add(new MigrationCommand(
                    rawSqlBuilder.Build(history.GetInsertScript(new HistoryRow(package.Id, package.ProductVersion))),
                    context,
                    commandLogger));

                Console.WriteLine($"正在执行迁移：{package.Id}（{package.Commands.Count} 条命令）");
                if (package.Commands.Any(command => command.SuppressTransaction))
                {
                    Console.WriteLine("此迁移含有不能使用事务的命令；执行中断时可能需要先处理已提交的部分。");
                }

                await executor.ExecuteNonQueryAsync(
                    commands,
                    connection,
                    state,
                    commitTransaction: true,
                    cancellationToken: cancellationToken);

                completed++;
                Console.WriteLine($"迁移完成：{package.Id}");
            }

            Console.WriteLine($"数据库迁移完成，共执行 {completed} 个迁移。");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Console.Error.WriteLine($"迁移已取消，已完成 {completed} 个迁移。重新运行时会跳过已完成的迁移。");
            throw;
        }
        catch
        {
            var current = state.CurrentMigrationId is null ? "迁移准备或顺序检查" : $"迁移 {state.CurrentMigrationId}";
            Console.Error.WriteLine($"{current}失败，已完成 {completed} 个迁移。后续迁移尚未执行。");
            throw;
        }
        finally
        {
            // 先回滚尚未提交的事务，再释放显式锁，避免 SQLite 的解锁 DELETE
            // 加入待回滚事务而留下锁记录。即使回滚或释放锁失败，也关闭连接。
            // 连接归 DbContext 所有，所有者负责最终 Dispose。
            try
            {
                if (state.Transaction is not null)
                {
                    await state.Transaction.DisposeAsync();
                    state.Transaction = null;
                }
            }
            finally
            {
                try
                {
                    if (state.DatabaseLock is not null)
                    {
                        await state.DatabaseLock.DisposeAsync();
                        state.DatabaseLock = null;
                    }
                }
                finally
                {
                    await connection.CloseAsync();
                }
            }
        }
    }

    private static IReadOnlyList<MigrationPackage> ValidateSequence(
        IReadOnlyList<MigrationPackage> packages,
        IReadOnlyList<HistoryRow> applied)
    {
        var appliedIndexes = applied
            .Select((row, index) => (row.MigrationId, index))
            .ToDictionary(item => item.MigrationId, item => item.index, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new List<MigrationPackage>();
        string? expectedPrevious = applied.LastOrDefault()?.MigrationId;

        foreach (var package in packages)
        {
            if (!seen.Add(package.Id))
            {
                throw new InvalidOperationException($"存在重复的迁移编号：{package.Id}。尚未执行任何待处理迁移。");
            }

            if (appliedIndexes.TryGetValue(package.Id, out var appliedIndex))
            {
                var actualPrevious = appliedIndex == 0 ? null : applied[appliedIndex - 1].MigrationId;
                if (!string.Equals(package.PreviousId, actualPrevious, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"已执行迁移 {package.Id} 的前置迁移与数据库历史不一致，可能存在迁移分支。尚未执行任何待处理迁移。");
                }

                continue;
            }

            if (!string.Equals(package.PreviousId, expectedPrevious, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"迁移 {package.Id} 的前置迁移为 {package.PreviousId ?? "无"}，"
                    + $"当前应为 {expectedPrevious ?? "无"}。请补齐缺失文件或检查迁移分支。尚未执行任何待处理迁移。");
            }

            if (expectedPrevious is not null && StringComparer.Ordinal.Compare(package.Id, expectedPrevious) <= 0)
            {
                throw new InvalidOperationException($"迁移 {package.Id} 的编号必须晚于 {expectedPrevious}。尚未执行任何待处理迁移。");
            }

            pending.Add(package);
            expectedPrevious = package.Id;
        }

        return pending;
    }
}