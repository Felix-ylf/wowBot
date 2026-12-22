# 账号密码与 JWT 认证

密码按现有约定明文保存并比较。服务使用 HS256 JWT access token，refresh token 使用随机字符串。原 OpenIddict `/connect/token`、`/connect/revoke` 接口由以下接口替代。

| 接口 | 请求 JSON | 行为 |
| --- | --- | --- |
| `POST /api/auth/login` | `{"code":"admin","password":"..."}` | 返回 token 对 |
| `POST /api/auth/refresh` | `{"refreshToken":"..."}` | 返回新的 token 对，旧 token 对立即失效 |
| `POST /api/auth/logout` | 无，携带 Bearer access token | 注销当前会话 |

响应字段为 `accessToken`、`refreshToken`、`tokenType`（Bearer）、`expiresIn`（秒）、`accessExpiresAtUtc`、`refreshExpiresAtUtc`。访问业务接口使用 `Authorization: Bearer <accessToken>`。登录或刷新失败返回 401；没有管理权限返回 403。

access token 默认 30 分钟，refresh token 的会话绝对有效期默认 7 天，刷新不会无限延长会话。客户端须串行刷新，成功后同时替换两个 token。重复使用旧 refresh token 返回 401。临近会话到期时 access token 到期时间也限制在会话有效期内。

`t_AuthenticationSession` 保存用户、用户版本、JWT 的 jti、refresh token 的 SHA-256 哈希和过期/撤销状态，不保存可直接使用的 token 原文。JWT 不包含密码。每次请求先检查 JWT 签名、签发者、接收者和有效期，再检查数据库会话；因此退出、改密、删除账号后旧凭证立即失效。刷新使用数据库条件更新，保证同一凭证最多成功使用一次。

会话实体继承 `Base`，使用数据库生成的 long 主键。登录先保存会话，再将实际主键写入 JWT 的 `sid`；`jti` 仍为 Guid。创建时初始化基类字段，刷新及撤销时更新 `UpdatedAtUtc`、`UpdatedByUserId` 和 `Version`。管理员修改他人密码时，撤销记录的更新人是实际操作的管理员。刷新条件同时检查会话版本和旧 refresh token 哈希。

## 配置

`Jwt:Issuer`、`Jwt:Audience`、`Jwt:AccessTokenMinutes`、`Jwt:RefreshTokenDays` 在 Service/appsettings.json 中配置。生产部署必须设置 `Jwt:SigningKey`（环境变量名 `Jwt__SigningKey`），内容为至少 32 字节随机数据的 Base64。多实例必须使用相同的密钥。可用 PowerShell 生成：

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

开发环境不配置密钥时使用进程内临时密钥，重启会使现有 access token 失效，持久化的 refresh token 仍可刷新。生产环境不允许空密钥。

## 数据库升级

使用现有 DBMigrations 工具。已为 PostgreSql 和本地 SQLite 迁移链生成 `ReplaceOpenIddictWithJwt` 迁移（SQLite 目录沿用仓库现有忽略规则）；迁移删除旧 OpenIddict 表及其登录凭证，保留用户表并建立会话表，升级后用户需要重新登录。SQLite 迁移还将管理员种子时间和版本固定为稳定值，不修改账号或密码。请先检查生成的 SQL，再执行迁移。

其他数据库提供程序使用指向目标数据库及其迁移目录的配置生成相应迁移：

```powershell
dotnet run --project src/DBMigrations -- generate ReplaceOpenIddictWithJwt --config <配置文件>
dotnet run --project src/DBMigrations -- apply --config <配置文件>
```

服务不会自动修改数据库结构。已有数据库必须先完成对应迁移；不要对已有用户数据的数据库使用一套缺失历史记录的初始迁移。可定期清理已过期或已撤销的会话记录。

继承 `Base` 的升级另追加 `UseBaseForAuthenticationSession` 迁移，保留所有历史迁移。由于旧会话 Guid 主键无法直接转换为自增 long，此迁移在事务中重建会话表并恢复索引、外键，清除旧会话，用户需重新登录；用户表及账号密码不变。SQLite 和 PostgreSql 的迁移已生成，SQLite 版本通过含旧会话数据的升级测试；PostgreSql 已验证迁移校验和与模型快照，未连接实际 PostgreSql 数据库执行。其他数据库需要根据提供程序审查主键类型转换，不能直接执行自动生成的类型转换 SQL。

接口示例见 `src/Service/Service.http`。集成验证脚本为 `tests/Test-Authentication.ps1`，仅创建独立 SQLite 测试数据库。

在 Windows PowerShell 7 中运行 `./tests/Test-Authentication.ps1` 验证新库；运行 `./tests/Test-Authentication.ps1 -Upgrade` 验证旧会话结构升级、用户数据保留，以及升级后的登录、刷新、审计字段和注销。升级测试使用本地 SQLite 历史迁移目录。

## 客户端登录恢复

Windows 客户端使用 DPAPI CurrentUser 加密保存凭证，按服务器地址隔离，存放于当前用户 LocalAppData/wowBot/sessions。不保存密码。关闭程序不注销；启动调用 GET /api/auth/me 确认会话。断网保留凭证，可点击登录重试。

业务请求在 access token 剩余不足一分钟时串行刷新；401 时最多刷新并重试一次。每次刷新替换并原子保存完整 token 对，保持服务端原有 7 天绝对期限。POST /api/auth/logout 仅注销当前会话；POST /api/auth/logout-all 注销当前账号所有会话。

服务端启动及每 24 小时清理 refresh token 已过期超过 7 天的会话，保留短期审计记录。

验证：dotnet run --project wowBot/tests/AuthPersistence/AuthPersistence.csproj。测试使用模拟 HTTP 服务，覆盖实例重建恢复、断网保留、并发刷新和退出清除。
