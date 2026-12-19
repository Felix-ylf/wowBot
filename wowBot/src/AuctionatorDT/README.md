# AuctionatorDT

基于 `E:\新建文件夹\Auctionator` 的 Auctionator 360 完整源码制作的替代插件，当前版本为 `360-DT.1`，额外提供拍卖行挂单 JSON 导出。本次不修改 wowBot 的 API 或数据库，不上传数据。

保留原版源文件、库、图片、各版本加载分支、购买/出售/撤单、购物清单、搜索、价格数据库、历史记录、提示和设置功能；仅调整插件加载名称、版本读取、图片路径并追加导出模块。内部 `Auctionator` 全局 API、界面名称及 `AUCTIONATOR_*` 配置名保持兼容。来源和版权见原始 LICENSE。

## 安装与替换

### 360-DT.1 更新

同步上游 360 的价格数据库分批序列化与首次初始化相关修复，以及现代拍卖行设置中铜币输入框的显示修复。关闭拍卖行时提前处理价格库，减少退出时的保存压力。

保留本项目的全量扫描导出逻辑、`AuctionatorDT_Export` 存储变量、schemaVersion 1 JSON 格式、`/adt export` 命令和 `Decode-Export.ps1`。上游现代/旧式全量扫描代码与上一版一致，导出继续以本项目实现为准。

已有 AuctionatorDT 用户退出游戏后替换插件目录即可，保留原有 SavedVariables；首次从原版切换请按下述步骤操作。

1. 完全退出游戏，将整个 `AuctionatorDT` 目录复制到当前客户端的 `Interface\AddOns\AuctionatorDT`。
2. 在插件列表中停用原 `Auctionator`，启用 `AuctionatorDT`。本插件已包含全部源码，不依赖原插件。两者不能同时启用。
3. 若需保留原配置和价格库：先备份，再将账号级 `WTF\Account\<账号>\SavedVariables\Auctionator.lua` 复制为同目录下的 `AuctionatorDT.lua`。每个角色的 `WTF\Account\<账号>\<服务器>\<角色>\SavedVariables\Auctionator.lua` 同样复制为 `AuctionatorDT.lua`。必须在游戏完全退出时操作；新插件已产生数据时，请先备份目标文件。无需替换文件内的变量名。
4. 原来的 `/auctionator` 等命令、操作入口继续使用。原版 TOC 的客户端版本及条件加载分支全部保留；本项目实际目标是无限版本，尚未进行游戏内验证。依赖原插件名称的第三方插件可能需要调整依赖声明。

## 导出

在拍卖行内通过原有 Auctionator 界面执行**全量扫描**。扫描完成后，新增模块分帧处理原始挂单，聊天框显示“已准备 N 条挂单”后：

- `/adt export`：打开 JSON 复制窗口，Ctrl+A、Ctrl+C 后粘贴到 UTF-8 JSON 文件。
- `/adt`：查看导出是否存在。
- `/reload` 或正常退出游戏：由游戏将最新导出写入账号级 `WTF\Account\<账号>\SavedVariables\AuctionatorDT.lua` 的 `AuctionatorDT_Export` 变量。

数据量大时建议使用 SavedVariables，随后运行附带的离线解码脚本：

```powershell
.\Decode-Export.ps1 -SavedVariablesPath 'D:\游戏\WTF\Account\账号\SavedVariables\AuctionatorDT.lua' -OutputPath '.\auction-snapshot.json'
```

脚本将十六进制 UTF-8 数据转换成 JSON，不执行 Lua，不联网；输出文件已存在时拒绝覆盖。插件只保留最近一次有效导出，下一次扫描前需要自行另存历史；导出失败、空扫描不覆盖上次结果。强制结束游戏可能没有写盘。已有导出在重新登录后仍可通过 `/adt export` 复制。

## 字段与实体映射

顶层包含 `schemaVersion`、`scanId`、`capturedAt`（Unix 秒，UTC）、`realm`、`faction`、`locale`、客户端版本、`sourceCount`、`skippedCount`、`listings`。`coverage` 明确表示来源是 Auctionator 返回的扫描结果，而非已验证整个市场完整性。

| 导出字段 | 后续实体映射 |
| --- | --- |
| itemId、name、qualityId、classId、subclassId、itemLevel、requiredLevel、vendorSellPriceCopper | AuctionItem 对应字段 |
| itemLink | AuctionItemVariant 的原始变体依据，保留附魔、随机属性等信息 |
| quantity、bidCopper、buyoutCopper、timeLeft | AuctionListing 对应字段 |
| capturedAt、scanId、sourceCount、skippedCount | 采集批次、快照元数据 |
| rawAuctionInfo | 原扫描结果全部返回值，数字下标作为 JSON 对象键保留 |

所有金额单位为铜币，`buyoutCopper` 是整组一口价，没有一口价时不输出该字段；不伪造商品单价。`bidCopper` 优先当前竞价，否则起拍价。物品缓存未返回的字段省略。

`sourceIndex` 仅是本次扫描中的行号，**不是真实 ApiAuctionId**；当前扫描数据不提供可靠的拍卖 ID，也不提供 API 的规则集编号和拍卖行编号，因此不编造这些值。后续入库需明确对应区域/市场及编号映射方案。`timeLeft` 保留上游原始档位；旧式扫描没有这个字段时省略，不推算到期时间。

`sourceCount` 是 Auctionator 实际回调的行数，`skippedCount` 仅统计导出器跳过的无效行。上游自身可能已过滤缺失数据，不能把此数量视为全市场完整性证明。未取得有效挂单时保留旧导出，不能据此清空数据库。

## 验证

本次更新已比对 360 的原始 698 个文件：除 TOC 重命名、8 个文件中的加载名称/资源路径调整和 CHANGELOG 行尾空格清理外，原版文件保持一致。TOC 和 XML 的 664 处脚本/包含引用均存在，347 个 Lua 文件通过 Fengari 语法检查。

`tests/export.lua` 使用模拟游戏接口验证扫描监听、当前竞价/起拍价、一口价缺失、中文与特殊字符、空结果保留旧数据及 600 条挂单分帧处理。在本目录运行 `lua tests/export.lua`（或 `fengari tests/export.lua`）输出可供解码脚本使用的 SavedVariables 测试数据。本次更新已重新运行该测试，并通过 `Decode-Export.ps1` 成功还原 600 条挂单，完成 SavedVariables 到 JSON 的往返验证。

以上不代替真实客户端测试：尚未验证游戏内界面、拍卖操作和实际服务器返回；原版已有问题也会随完整源码保留。
