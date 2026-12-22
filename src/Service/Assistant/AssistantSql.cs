using System.ComponentModel;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;
using cn.felix.wowBot.Agent.Database;
using cn.felix.wowBot.Model.Assistant;

namespace cn.felix.wowBot.Service.Assistant;

public sealed class AssistantSql(DatabaseAgent database, IConfiguration configuration)
{
    private readonly HashSet<string> Tables = new(configuration.GetSection("Assistant:AllowedTables").Get<string[]>() ?? [], StringComparer.OrdinalIgnoreCase);
    private bool schemaRead;
    public List<AssistantChart> Charts { get; } = [];
    public List<string> Sources { get; } = [];
    public void Reset() { schemaRead = false; Charts.Clear(); Sources.Clear(); }

    [Description("先调用此工具了解真实拍卖行表结构、字段类型、枚举和关联，返回当前数据库 SQL 方言。之后按用户需求自行编写 SQL。")]
    public object GetAuctionSchema()
    {
        var tables = new List<object>();
        foreach (var entity in database.Model.GetEntityTypes())
        {
            var name = entity.GetTableName();
            if (name is null || !Tables.Contains(name)) continue;
            var store = StoreObjectIdentifier.Table(name, entity.GetSchema());
            var columns = new List<object>();
            foreach (var property in entity.GetProperties())
                columns.Add(new { Name = property.GetColumnName(store), Type = property.GetColumnType(), property.IsNullable, PrimaryKey = property.IsPrimaryKey() });
            tables.Add(new { Name = name, Schema = entity.GetSchema(), Columns = columns });
        }
        schemaRead = true;
        return new
        {
            Dialect = database.Database.ProviderName, Tables = tables,
            AllowedTables = Tables, AllowedFunctions = ReadOnlySqlPolicy.Functions, ReadOnly = true,
            ConfigurationStatus = Tables.Count == 0 ? "未配置 Assistant:AllowedTables，SQL 不能读取任何表。" : "按 AllowedTables 配置开放读取。",
            Relationships = new[] {
                "t_AuctionListing.SnapshotId -> t_AuctionSnapshot.Id; VariantId -> t_AuctionItemVariant.Id",
                "t_AuctionSnapshot.RulesetHouseId -> t_AuctionRulesetHouse.Id; BatchId -> t_AuctionCollectionBatch.Id; ReusedSnapshotId -> t_AuctionSnapshot.Id",
                "t_AuctionRulesetHouse.HouseId -> t_AuctionHouse.Id; RulesetId -> t_AuctionRuleset.Id",
                "商品字典: ItemVariant.Region/ApiItemId = Item.Region/ApiItemId，结合 Snapshot.Namespace = Item.StaticNamespace；选择一种 Locale 避免 JOIN 重复累计数量。数据库没有物理外键。"
            },
            Notes = new[] {
                "所有表名及字段名建议双引号引用，尤其 PostgreSQL 大小写敏感。金额是整数铜币，金币=铜币/10000.0；时间为 UTC。",
                "Snapshot/CollectionBatch.Status: Pending=0, Running=1, Succeeded=2, Partial=3, Failed=4, NotModified=5。SourceType: Auctions=0, Commodities=1。",
                "Partial 是局部扫描；NotModified 可沿 ReusedSnapshotId 找实际挂单快照，不重复累计。失败和进行中快照不用于行情结论。",
                "Listing 是每个快照、商品变体、单价的数量汇总；SUM(Quantity) 是挂单数量，COUNT(*) 是价位记录数，均非销量。有效一口价要求 UnitPriceCopper>0、Quantity>0。",
                "Item.ClassId/SubclassId/QualityId/ItemLevel 等可用于分类、品质和等级分析。先查询已有类别及样本名称，不凭空假定某类别编码。",
                "Item.RawJson 和 Variant 的 JSON 字段可补充属性；缺失字典、语言或类别不代表商品不存在。",
                "支持只读 SELECT、WITH、JOIN、聚合、窗口函数、子查询。值可通过 parametersJson 传入，例如 {\"name\":\"%草%\"}，SQL 使用 @name。",
                "每次最多返回 500 行、约 64000 字符；截断时改用聚合或按明确排序分页，不把子集当全量。查询超时20秒。",
                "可通过 chartLabelColumn/chartValueColumn 指定结果列生成图表；数值须在 SQL 中计算好，图表最多100行。"
            }
        };
    }

    [Description("直接执行你根据真实表结构生成的只读 SQL，可自由 JOIN/聚合/分类/跨快照比较。先调用 GetAuctionSchema。参数 JSON 是简单键值对象。返回列名、行、是否截断、SQL来源或可修正的错误。")]
    public async Task<object> ExecuteAuctionSqlAsync(string sql, CancellationToken cancellationToken,
        string parametersJson = "{}", string? chartLabelColumn = null, string? chartValueColumn = null,
        string chartTitle = "查询结果", string chartUnit = "数值")
    {
        if (!schemaRead) return new { Success = false, error = "请先调用 GetAuctionSchema 了解结构和方言。" };
        try
        {
            using var table = await database.QueryReadOnlyTableAsync(sql, parametersJson, Tables, cancellationToken);
            var columns = table.Columns.Cast<System.Data.DataColumn>().Select(c => c.ColumnName).ToList();
            var rows = table.Rows.Cast<System.Data.DataRow>()
                .Select(row => row.ItemArray.Select(value => value is DBNull ? null : value).ToArray()).ToList();
            var truncated = table.ExtendedProperties["Truncated"] is true;
            var source = $"SQL 查询（UTC {DateTime.UtcNow:O}，返回 {rows.Count} 行，截断={truncated}）\n{sql}\n参数：{parametersJson}";
            Sources.Add(source);
            string? chartError = null;
            if (chartLabelColumn is not null && chartValueColumn is not null && Charts.Count < 4)
            {
                int label = columns.IndexOf(chartLabelColumn), value = columns.IndexOf(chartValueColumn);
                if (label < 0 || value < 0) chartError = "图表列名不存在，请使用唯一列别名。";
                else
                {
                    var labels = new List<string>(); var values = new List<double>();
                    foreach (var row in rows.Take(100))
                    {
                        if (row[value] is not (byte or short or int or long or float or double or decimal)) continue;
                        var number = Convert.ToDouble(row[value]); if (!double.IsFinite(number)) continue;
                        labels.Add(Convert.ToString(row[label]) ?? "空值"); values.Add(number);
                    }
                    if (values.Count > 0) Charts.Add(new(chartTitle + (truncated || rows.Count > 100 ? "（结果节选，最多100行）" : ""), chartUnit, labels, values));
                }
            }
            return new { Success = true, RowCount = rows.Count, Empty = rows.Count == 0, ResultNote = rows.Count == 0 ? (truncated ? "结果因大小限制未返回，请缩小查询列。" : "本次查询无匹配行，不可据此生成商品或价格。") : "仅使用返回行中的事实；聚合空值不代表零价格。", Columns = columns, Rows = rows, Truncated = truncated, RowLimit = 500, Source = source, ChartError = chartError };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return new { Success = false, error = "SQL 超时20秒，请优化筛选、连接或聚合。" }; }
        catch (SqliteException) when (cancellationToken.IsCancellationRequested) { throw new OperationCanceledException(cancellationToken); }
        catch (SqliteException ex) { return new { Success = false, error = ex.SqliteErrorCode == 9 ? "SQL 超时或被中断，请优化查询。" : ex.Message }; }
        catch (PostgresException ex) { return new { Success = false, error = ex.MessageText, code = ex.SqlState }; }
        catch (Exception ex) when (ex is ArgumentException or JsonException or InvalidOperationException)
        { return new { Success = false, error = ex.Message }; }
    }

}

