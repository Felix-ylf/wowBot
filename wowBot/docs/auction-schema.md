# 拍卖行数据表设计

所有实体继承 Entity.Base，复用 Id、审计时间、操作用户、IsSystemDefault 和 Version 并发标记。创建实体时沿用项目约定调用 Initialization()；不重新声明这些字段。API 编号与本地主键分离。

| 表 | 用途 | 唯一约束 |
| --- | --- | --- |
| t_AuctionRuleset | 区域内规则集 | Region + ApiRulesetId |
| t_AuctionHouse | 区域内拍卖行 | Region + ApiHouseId |
| t_AuctionRulesetHouse | 规则集与拍卖行多对多映射 | RulesetId + HouseId |
| t_AuctionCollectionBatch | 一轮采集范围、起止时间、完整性与错误 | Id |
| t_AuctionSnapshot | 一次接口请求及响应、缓存标记、来源和解析状态 | Id（允许重试留痕） |
| t_AuctionItem | 可缺失的本地化物品字典 | Region + StaticNamespace + ApiItemId + Locale |
| t_AuctionItemVariant | 同物品不同属性的完整变体 | Region + GameVersion + ApiItemId + VariantHash |
| t_AuctionListing | 快照中的逐条挂单 | SnapshotId + ApiAuctionId |

## 字段及采集约定

- 当前模型用于 Forever；市场的区域内编号按接口索引解析，不能按拍卖行名称去重。
- RulesetHouse 保留请求来源；统计时按区域与拍卖行去重，不跨规则集重复累计同一市场。
- Batch 的 ExpectedSnapshotCount 在采集开始前确定。只有预期来源全部成功或有效复用，才能标记 Succeeded；部分失败为 Partial。
- Snapshot.SourceType 区分 Auctions 与 Commodities。RequestUrl 不得包含 token 或 secret。
- FetchedAtUtc 是请求时间，SourceModifiedAtUtc 是服务端数据更新时间，两者不可混用。
- HTTP 304 使用 NotModified 和 ReusedSnapshotId 指向之前成功的同市场、同类型快照；不插入空挂单冒充清空市场。
- RawJson 存原始响应，ContentHash 存 UTF-8 响应的 SHA256。网络错误允许 HttpStatusCode 为空；解析失败保留错误及响应。
- VariantHash 由规范化完整 item JSON 计算 SHA256：对象属性按键排序，数组保留顺序，编码与数字表示保持一致。未知属性也参与计算。
- RawItemJson 保留完整物品对象；Context、BonusListsJson、ModifiersJson 是便于读取的拆分字段。
- 物品字典与变体不设置强制外键：接口物品资料可能缺失，且字典有不同语言与静态版本。查询按区域、物品编号及所需版本和语言关联。
- ApiAuctionId 仅在快照内唯一，不能作为全局主键，也不能凭消失判断成交。
- Quantity 使用 long。BidCopper、BuyoutCopper、UnitPriceCopper 使用可空 long，单位均为铜币。缺失不等于零。
- BuyoutCopper 保存普通挂单整组价格；UnitPriceCopper 保存商品单价。不持久化可重算的均价、总价或最低价。
- TimeLeft 保存原始档位字符串，允许未来新增值，不推导准确到期时间。
- Name、品质、分类、等级、商店售价等物品字段可空；LookupHttpStatusCode 与 ResolvedAtUtc 跟踪补全状态。
- 所有表之间仅通过 ID 字段在业务层关联，不配置数据库外键或级联删除。保留关联字段的查询索引与业务唯一索引；关联数据的校验和清理由业务代码负责，直接删除父记录不会自动删除关联记录。
- 所有时间使用 UTC。价格分布、市场最低价、价格历史由挂单和快照派生，暂不增加重复汇总表。

## 接入情况

现已接入 AuctionatorDT 文件导入：客户端解析后调用 `POST /api/auctions/imports`，服务端在事务内写入已有实体。插件来源使用独立命名空间和负数本地编号，具体约定及使用方法见 [auction-import.md](auction-import.md)。以下为初始模型设计记录。

实体、DbSet、EF Core 字段长度、唯一索引和查询索引已配置，不建立数据库外键。
已有数据库中的外键需要通过 DBMigrations 生成并执行迁移才能移除；仅更新服务代码不会修改已有表结构。SQLite 迁移会重建相关表并复制原有数据、恢复索引。

在仓库的 `wowBot` 目录运行（迁移目录必须保留原有完整历史）：

```powershell
dotnet run --project src/DBMigrations -- generate RemoveDatabaseForeignKeys --config src/DBMigrations/appsettings.json
# 审阅生成的 SQL 后执行：
dotnet run --project src/DBMigrations -- apply --config src/DBMigrations/appsettings.json
```

其他数据库提供程序应使用对应配置及迁移历史生成迁移。

回归验证：`dotnet run --project tests/DatabaseRelations.Tests` 检查新库无外键、业务 ID 查询和独立删除；追加 `-- src/DBMigrations/Migrations` 可验证本地 `RemoveDatabaseForeignKeys` 迁移链，在临时数据库检查旧外键阻止删除、升级后数据和索引保留，以及重复执行迁移。
