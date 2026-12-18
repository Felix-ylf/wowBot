# AuctionatorDT 导入

## 使用

1. 游戏中完成 AuctionatorDT 全量扫描，等“已准备 N 条挂单”后输入 `/reload`。
2. wowBot 中登录服务器，进入 **离线拍卖行 → 数据导入**。
3. 选择 `WTF\Account\<账号>\SavedVariables` 目录，点击“保存并刷新”。选择 `AuctionatorDT.lua`；也可以选择存放 `/adt export` JSON 的目录。
4. 选择区域（默认 `cn`），点击“读取并解析”，核对服务器、阵营、扫描时间和数量。表格预览前 100 条。
5. 点击“提交入库”，客户端使用现有登录令牌调用 `POST /api/auctions/imports`。成功后刷新采集批次，在“市场查询”中查看该批次。

目录和区域保存在 `%AppData%\wowBot\AuctionHouse\import.json`。只读取所选目录这一层的 `AuctionatorDT.lua` 和 `.json` 文件；不执行 Lua，也不递归扫描其他账号。点击“读取并解析”会重新读取磁盘数据；提交的是已预览的内存快照，文件随后变化不会悄悄替换提交内容。

## API 和数据约定

请求体为 `{ "region": "cn", "export": <插件导出的 JSON 对象> }`，需 Bearer 登录令牌。响应包含 `batchId`、`snapshotId`、`listingCount`、`alreadyImported`。

- 支持 schemaVersion=1、AuctionatorDT、Forever 的全量扫描结果。校验元数据、时间、条数、行号唯一性、物品链接和价格范围；客户端校验之外，服务端独立校验。
- 最大 100000 条挂单；文件读取上限 128 MB，解码 JSON 上限 48 MB，API 请求上限 64 MB。更大的数据暂不支持分片。
- 事务创建或复用规则集、拍卖行、关联、物品字典、变体，并创建批次、快照和挂单。失败整体回滚。没有增加实体或数据库列，使用现有拍卖行表；目标库仍需已应用现有表结构。
- `region + scanId` 为导入身份，同一身份相同内容返回原批次；相同身份不同内容返回 409。内容使用属性排序后的 JSON 计算 SHA256，原始挂单返回值保留在快照 JSON 中。串行化事务隔离避免并发重复写入；发生数据库并发冲突时可重试同一份数据。
- 插件没有官方拍卖/市场编号。本地规则集使用 `ApiRulesetId=-1`，本地市场使用服务器和阵营名称的稳定负数哈希，挂单使用 `ApiAuctionId=-sourceIndex`。**负数是本地标识，不是 Blizzard API ID**。如已有其他采集程序使用负数，需要先统一编号约定。命名空间 `addon-forever-<region>-<locale>`、变体版本 `addon-forever` 将字典和变体与外部 API 来源隔离。
- 市场按所选区域、导出服务器、阵营分组；不能自动判断跨服共享市场，也不能识别导出未记录的中立拍卖行。不会跨来源合并市场。
- 完整 item 字符串作为变体依据，去除本地化显示名称；不凭物品 ID 合并不同属性。快照保留原始物品链接。竞价和整组一口价均为铜币，缺失一口价保持 null，不写入伪造的商品单价。
- 批次和快照标记为 Partial：插件扫描结果不能证明全市场完整。`SuccessfulSnapshotCount=1` 表示这一份导出写入成功，不表示市场覆盖完整。客户端显示“部分完成”属于预期。
- 查询插件数据时使用该快照对应的物品命名空间，避免其他语言或外部 API 字典覆盖显示。历史批次仍共用可更新的物品字典；快照 RawJson 保留当时原始属性。
- 超时或连接中断时，客户端无法断言服务端是否已提交；重试同一份解析数据即可，服务端执行重复检查。用户重新登录后也可重试。

## 验证

```powershell
dotnet run --project .\tests\AuctionImport.Tests\AuctionImport.Tests.csproj
```

检查使用 SQLite 内存数据库，覆盖 SavedVariables/JSON 解析、中文、缺失一口价、恶意 Lua 内容拒绝、数据校验、实体映射、重复导入、变体区分、事务回滚，以及现有列表查询能读到导入数据。不会写入配置中的业务数据库。
