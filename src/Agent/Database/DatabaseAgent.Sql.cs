using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using SQLitePCL;

namespace cn.felix.wowBot.Agent.Database;

public partial class DatabaseAgent
{
    // Execute model-generated SQL through this context; no fixed business projection or DTO.
    public async Task<DataTable> QueryReadOnlyTableAsync(string sql, string parametersJson,
        IEnumerable<string> allowedTables, CancellationToken cancellationToken = default)
    {
        ReadOnlySqlPolicy.ValidateSql(sql);
        if (Database.CurrentTransaction is not null)
            throw new InvalidOperationException("动态查询不能加入已有业务事务。");
        var connection = Database.GetDbConnection();
        if (connection is not SqliteConnection && connection is not NpgsqlConnection)
            throw new InvalidOperationException("动态只读查询目前支持 SQLite 和 PostgreSQL。");
        var Tables = new HashSet<string>(allowedTables, StringComparer.OrdinalIgnoreCase);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await Database.OpenConnectionAsync(ct);
        try
        {
            await using var efTransaction = await Database.BeginTransactionAsync(ct);
            var transaction = efTransaction.GetDbTransaction();
            if (connection is SqliteConnection sqlite)
            {
                var watch = Stopwatch.StartNew();
                raw.sqlite3_progress_handler(sqlite.Handle, 1000, _ => ct.IsCancellationRequested || watch.Elapsed.TotalSeconds > 20 ? 1 : 0, null);
                raw.sqlite3_set_authorizer(sqlite.Handle, (strdelegate_authorizer)((_, action, a, b, db, trigger) => action switch
                {
                    raw.SQLITE_SELECT or raw.SQLITE_RECURSIVE => raw.SQLITE_OK,
                    raw.SQLITE_READ => (db == "main" || (string.IsNullOrEmpty(db) && string.IsNullOrEmpty(b))) && Tables.Contains(a) ? raw.SQLITE_OK : raw.SQLITE_DENY,
                    raw.SQLITE_FUNCTION => ReadOnlySqlPolicy.Functions.Contains(b) ? raw.SQLITE_OK : raw.SQLITE_DENY,
                    // The service owns the transaction; generated SQL cannot contain transaction commands.
                    raw.SQLITE_TRANSACTION => raw.SQLITE_OK,
                    _ => raw.SQLITE_DENY
                }), null);
            }
            else
            {
                await using var setup = connection.CreateCommand(); setup.Transaction = transaction;
                setup.CommandText = "SET TRANSACTION READ ONLY; SET LOCAL statement_timeout = '20s'; SET LOCAL search_path = pg_catalog, public";
                await setup.ExecuteNonQueryAsync(ct);
                await VerifyPostgresRole(connection, transaction, Tables, ct);
            }

            await using var command = connection.CreateCommand();
            command.Transaction = transaction; command.CommandTimeout = 20;
            // The wrapper ensures a bounded result set even when the model omits LIMIT.
            command.CommandText = $"SELECT * FROM ({sql}) AS assistant_result LIMIT 501";
            using var parameters = JsonDocument.Parse(parametersJson);
            if (parameters.RootElement.ValueKind != JsonValueKind.Object) throw new ArgumentException("parametersJson 必须是对象。");
            foreach (var item in parameters.RootElement.EnumerateObject())
            {
                if (!Regex.IsMatch(item.Name, "^[a-zA-Z_][a-zA-Z0-9_]{0,63}$")) throw new ArgumentException("参数名无效。");
                var parameter = command.CreateParameter(); parameter.ParameterName = "@" + item.Name;
                parameter.Value = item.Value.ValueKind switch
                {
                    JsonValueKind.String => item.Value.GetString()!, JsonValueKind.True => true, JsonValueKind.False => false,
                    JsonValueKind.Null => DBNull.Value, JsonValueKind.Number when item.Value.TryGetInt64(out var n) => n,
                    JsonValueKind.Number => item.Value.GetDouble(), _ => throw new ArgumentException("参数只支持字符串、数字、布尔或 null。")
                };
                command.Parameters.Add(parameter);
            }
            await using var reader = await command.ExecuteReaderAsync(ct);
            var table = new DataTable("QueryResult");
            for (int i = 0; i < reader.FieldCount; i++)
            {
                var name = reader.GetName(i);
                if (string.IsNullOrEmpty(name)) name = "Column" + (i + 1);
                var unique = name; var suffix = 2;
                while (table.Columns.Contains(unique)) unique = name + "_" + suffix++;
                table.Columns.Add(unique, typeof(object));
            }
            var truncated = false; var size = 0;
            while (await reader.ReadAsync(ct))
            {
                if (table.Rows.Count == 500) { truncated = true; break; }
                var values = new object[reader.FieldCount];
                reader.GetValues(values);
                size += JsonSerializer.Serialize(values.Select(v => v is DBNull ? null : v)).Length;
                if (size > 64000) { truncated = true; break; }
                table.Rows.Add(values);
            }
            table.ExtendedProperties["Truncated"] = truncated;
            return table;
        }
        finally
        {
            // Remove per-query callbacks before returning a shared EF connection to normal use.
            if (connection is SqliteConnection sqlite && sqlite.State == ConnectionState.Open)
            {
                raw.sqlite3_progress_handler(sqlite.Handle, 0, null!, null);
                raw.sqlite3_set_authorizer(sqlite.Handle, (strdelegate_authorizer)null!, null);
            }
            if (openedHere) await Database.CloseConnectionAsync();
        }
    }
    private static async Task VerifyPostgresRole(DbConnection connection, DbTransaction transaction, HashSet<string> Tables, CancellationToken ct)
    {
        await using var check = connection.CreateCommand(); check.Transaction = transaction;
        check.CommandText = "SELECT rolsuper OR rolcreaterole OR rolcreatedb OR rolbypassrls FROM pg_roles WHERE rolname = current_user";
        if (await check.ExecuteScalarAsync(ct) is not false) throw new InvalidOperationException("AI SQL 账号不得拥有管理权限。");
        check.CommandText = "SELECT n.nspname, c.relname FROM pg_class c JOIN pg_namespace n ON n.oid=c.relnamespace WHERE c.relkind IN ('r','v','m','f','p') AND n.nspname NOT IN ('pg_catalog','information_schema') AND n.nspname NOT LIKE 'pg_toast%' AND (has_table_privilege(current_user,c.oid,'SELECT') OR has_any_column_privilege(current_user,c.oid,'SELECT'))";
        await using var reader = await check.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            if (reader.GetString(0) != "public" || !Tables.Contains(reader.GetString(1)))
                throw new InvalidOperationException("AI SQL 账号拥有拍卖行表以外的读取权限，请收窄为 public 下 Assistant:AllowedTables 所列的表的 SELECT 权限。");
    }

}