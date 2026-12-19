# AuctionatorDT 导入

## 使用

全量扫描按钮上方并排显示“扫描 100%　导出 65%”。导出进度按合并、生成数据、编码和最终整理阶段推进，并非剩余时间估计；只有全部完成才显示 100%。等“导出 100%”或聊天提示“本次导出完成”后再 `/reload` 保存到磁盘。扫描期间导出显示“等待扫描”，失败或空结果显示对应状态。`/adt` 可随时查看具体阶段和处理数量；本次未完成时 `/adt export` 不打开旧数据。

1. 游戏中完成 AuctionatorDT 全量扫描，等“已准备 N 组价格档位”后输入 `/reload`。
2. wowBot 中登录服务器，进入 **离线拍卖行 → 数据导入**。
3. 选择 `WTF\Account\<账号>\SavedVariables` 目录，点击“保存并刷新”。下拉框列出目录中的所有 `.lua` 文件；存在 `AuctionatorDT.lua` 时默认选中，否则保持空选，可手动选择文件。
4. 区域固定为 `cn`，点击“读取并解析”，核对服务器、阵营、扫描时间和数量。表格预览前 100 条。“服务器名称补充”暂时默认填写“无限版本 PVE规则集”，可手动修改，仅在文件缺少服务器名称时使用；已有名称不会被覆盖，阵营仍从文件读取，原始文件不会被修改。
5. 点击“提交入库”，客户端使用现有登录令牌调用 `POST /api/auctions/imports`。成功后刷新采集批次，在“市场查询”中查看该批次。

目录和固定区域 `cn` 保存在 `%AppData%\wowBot\AuctionHouse\import.json`，旧设置中的其他区域不再使用。只列出所选目录这一层的 `.lua` 文件；不执行 Lua，也不递归扫描其他账号。点击“读取并解析”会重新读取磁盘数据；提交的是已预览的内存快照，文件随后变化不会悄悄替换提交内容。

## API 和数据约定

Lua SavedVariables 中的价格缓存可能包含二进制字节，读取器仅提取 ASCII 十六进制的 `AuctionatorDT_Export`，再严格按 UTF-8 解码其中的 JSON，不要求整个 Lua 文件是 UTF-8。若提示缺少导出数据，请启用 AuctionatorDT、完成全量扫描，等到“已准备 N 组价格档位”后 `/reload`；只有价格缓存的文件不能用于导入挂单。

请求体为 `{ "region": "cn", "export": <插件导出的 JSON 对象> }`，需 Bearer 登录令牌。响应包含 `batchId`、`snapshotId`、`listingCount`、`alreadyImported`。

- 支持 schemaVersion=1（旧明细）、2（旧分数价格汇总）和 3（整数铜价汇总）、AuctionatorDT、Forever 的全量扫描结果。校验元数据、时间、条数、行号唯一性、物品链接和价格范围；客户端校验之外，服务端独立校验。
- 不再设置 Lua 文件、导出 JSON、挂单条数和原始扫描条数的固定容量上限；仅导入 API 禁用应用层请求大小限制，其他接口不变。Lua 文件逐行读取，不将整个价格缓存保留在内存中；导出 JSON 和挂单仍在内存中解析，实际容量受客户端和服务端可用内存影响，暂不支持分片。客户端与服务端都需要更新；若部署在 IIS 或反向代理之后，还需按部署环境调整其请求大小限制。
- 事务创建或复用规则集、拍卖行、关联、物品字典、变体，并创建批次、快照和挂单。失败整体回滚。数据库结构以当前实体配置为准。
- `region + scanId` 为导入身份，同一身份相同内容返回原批次；相同身份不同内容返回 409。内容使用属性排序后的 JSON 计算 SHA256，快照只存采集摘要，不重复保存原始明细。串行化事务隔离避免并发重复写入；发生数据库并发冲突时可重试同一份数据。
- 插件没有官方拍卖/市场编号。本地规则集使用 `ApiRulesetId=-1`，本地市场使用服务器和阵营名称的稳定负数哈希。**负数是本地标识，不是 Blizzard API ID**。如已有其他采集程序使用负数，需要先统一编号约定。命名空间 `addon-forever-<region>-<locale>`、变体版本 `addon-forever` 将字典和变体与外部 API 来源隔离。
- 市场按所选区域、导出服务器、阵营分组；不能自动判断跨服共享市场，也不能识别导出未记录的中立拍卖行。不会跨来源合并市场。
- 完整 item 字符串作为变体依据，去除本地化显示名称；不凭物品 ID 合并不同属性。相同变体与整数铜币单价合并数量；竞价和时限不影响分组。未标一口价单独汇总。
- 批次和快照标记为 Partial：插件扫描结果不能证明全市场完整。`SuccessfulSnapshotCount=1` 表示这一份导出写入成功，不表示市场覆盖完整。客户端显示“部分完成”属于预期。
- 查询插件数据时使用该快照对应的物品命名空间，避免其他语言或外部 API 字典覆盖显示。历史批次仍共用可更新的物品字典；快照 RawJson 仅保留采集摘要。
- 超时或连接中断时，客户端无法断言服务端是否已提交；重试同一份解析数据即可，服务端执行重复检查。用户重新登录后也可重试。

## 验证

文件读取器的独立回归检查（无外部测试包依赖）：

```powershell
dotnet run --project .\tests\AuctionExportReader.Tests\AuctionExportReader.Tests.csproj
```

覆盖二进制价格缓存、中文内容、UTF-8 BOM、直接 JSON、缺失/重复导出、奇数长度十六进制、损坏 UTF-8 和 Lua 表达式拒绝。可在命令末尾追加 `-- <文件路径>` 检查实际文件。

```powershell
dotnet run --project .\tests\AuctionImport.Tests\AuctionImport.Tests.csproj
```

检查使用 SQLite 内存数据库，覆盖 SavedVariables/JSON 解析、中文、缺失一口价、恶意 Lua 内容拒绝、数据校验、实体映射、重复导入、变体区分、事务回滚，以及现有列表查询能读到导入数据。不会写入配置中的业务数据库。

## v3 汇总格式

插件在导出前按完整 item 字符串和整数铜币单价合并。单价为整组一口价除以数量后向下取整；每行保存物品资料、quantity（总数量）、unitPriceCopper（整数铜/件）、sourceListingCount（原始挂单条数）。未标价时省略 unitPriceCopper，服务端存 null；有价但不足 1 铜存 0。sourceIndex 仅用于传输行校验，不入库。sourceCount = 各行 sourceListingCount 之和 + skippedCount。

服务端兼容 v1 明细和 v2 分数单价文件，统一取整后聚合；v3 再次合并相同档位。listingCount 与批次记录数表示价格档位数。查询仍使用 batches/{batchId}/listings，单价仅返回 unitPriceCopper（可空整数铜），以及 quantity、variantId 等字段。PriceCopper/PriceQuantity 仅保留在旧 v2 导入兼容模型中，不再用于数据库和查询响应。客户端与服务端应同时更新。
