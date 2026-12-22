# AI 助手（协议 v3）

工具库和侧栏新增 AI 助手。支持文字对话、直接发送录音、取消请求、清空对话、回答播报以及 LiveCharts2 柱状图。对话和音频仅保存在当前客户端内存；清空或退出后不保留。

## 模型接入

服务端从 src/Service/appsettings.json 的 Assistant 节读取配置，使用 OpenAI 兼容的 Chat Completions 接口：

```json
"Assistant": {
  "Enabled": true,
  "Endpoint": "https://api.openai.com/v1",
  "Model": "供应商提供的支持工具调用的模型名称",
  "ApiKey": "供应商提供的密钥"
}
```

- 默认 Enabled=false，不调用模型；填写其他三项后改为 true，重启服务端。
- Endpoint 是接口基础地址（通常以 /v1 结尾），不要填写 /chat/completions；第三方或私有部署填写其提供的 OpenAI 兼容地址。
- Model 必须支持工具调用（function calling）。不兼容此协议的服务需要另外实现 IChatClient。
- ApiKey 示例为空，真实部署建议使用环境变量 Assistant__ApiKey 覆盖，避免将密钥提交到仓库。
- 启用后若缺少必要配置，服务启动会明确报错；“助手已就绪”仅表示已注册客户端，实际连接需发送问题验证。
- AssistantService 自行执行有界、顺序工具调用，不添加自动工具执行中间件。

前端不传 API Key、模型地址、系统提示或任意 SQL。模型密钥只在服务端配置。用户问题与工具结果会发送给最终选择的模型服务，部署时应按数据要求选择服务。

## 业务 API

接口继承现有全局登录鉴权。

- GET `/api/assistant/capabilities`：protocolVersion、chatAvailable、status、audioInputAvailable。
- POST `/api/assistant/chat`：`{"messages":[{"role":"user","text":"有哪些扫描批次？"}]}`。
- 响应为 application/x-ndjson，每行一个 JSON 事件并立即刷新：delta（text）为增量文字，done（response）携带完整 Text、Charts、Sources，error（text）表示失败。收到 done 才视为成功；提前断流视为失败。
- 模型使用流式调用；客户端逐行读取并更新文字。图表和来源在完成时展示，自动播报仅在成功完成后执行。取消或失败会移除本次未完成问答。
- 此版本需要同时更新并重启服务端与客户端；反向代理应关闭响应缓冲。模型供应商须支持流式工具调用。
- 最多 20 条消息，用户消息每条 4000 字，助手消息最多 24000 字，总共 24000 字；只接受 user/assistant，最后一条必须为 user。最多 12 轮模型调用（最后一轮总结）、每轮 4 个工具请求，整体超时 180 秒。
- 图表仅从数据库工具生成，不解析或执行模型生成的代码。图表标签、数值、标题和单位由 SQL 结果列及工具参数决定，支持负数；每张最多 100 行，节选会标注。

## 动态 SQL 分析

不预设业务查询或分析结论。模型先调用 `GetAuctionSchema` 获取 EF 数据库映射中的表、列、类型、主键，以及真实业务关联、枚举和单位说明，再自行生成当前数据库方言的 SQL，调用 `ExecuteAuctionSqlAsync`。助手直接调用注入的 DatabaseAgent.QueryReadOnlyTableAsync，复用该 DbContext 的连接并在查询事务中执行动态 SQL，返回标准 DataTable；助手层将 DataTable 的列和行转换为 JSON，DBNull 转为 null。不再创建额外的普通 DbContext，不使用 LINQ 查询或固定查询模板。错误返回模型供修正；模型可以继续查询、比较并总结。数据库实际结构若与映射不一致，应先执行项目迁移。

`Assistant:AllowedTables` 是允许读取的表名数组。当前配置为八张拍卖行表，修改配置并重启服务即可调整，无须编写查询方法。未配置时不开放任何表。结构工具同时告知模型允许的表和 SQL 函数。业务说明解释挂单、快照、局部扫描、字典多语言等事实，不规定用户必须问哪些问题。

- 支持 SELECT、WITH、JOIN、子查询、聚合、窗口函数；CTE 使用 `WITH name AS (...)`，不要在 CTE 名后另列列名。
- SQL 不带分号或注释。可传 `parametersJson` 简单对象，SQL 用 `@参数名` 引用。动态数值和文本通过数据库参数绑定。
- SQLite 复用 DatabaseAgent 连接；authorizer 在引擎层限制表、函数和写操作，progress handler 取消超时查询。finally 清除回调，查询结束回滚事务；原本已打开的连接保持打开，由本方法打开的连接由本方法关闭。
- PostgreSQL 同样复用当前 DatabaseAgent 连接，不再读取 Assistant:ReadOnlyConnectionString。查询使用只读事务和 statement_timeout，继续校验当前账号不得为管理员、不得读取 AllowedTables 以外的业务表/列；不满足时拒绝执行。生产环境需为 AI 注入具有相应受限权限的 DatabaseAgent；普通业务账号可能无法通过此校验。PostgreSQL 路径尚未实库联调。
- 目前适配 SQLite/PostgreSQL，其他数据库明确返回未适配，不执行生成的 SQL。
- 单条 SQL 最多 20000 字符，超时 20 秒；每次最多 500 行和约 64000 个序列化字符。截断状态返回模型，模型应聚合或分页。限制控制结果体积，不把分析范围固定为最近30次扫描或20件商品。
- 图表由 SQL 返回的标签列和数值列生成。来源展示实际 SQL、参数、执行时间和截断状态；回答仍须说明对应快照时间、市场和数据范围。
- SQL 和数据库文本不会作为系统指令执行；挂单不能证明成交、实际利润或销量，允许明确假设的估算分析。

## 语音

按住麦克风录音，松开直接发送音频，由模型理解并回答，不调用本地或云端转写服务。客户端使用 NAudio 录制 16kHz、16 位、单声道 PCM WAV；单条 0.1–60 秒，达到 60 秒自动结束并发送。离开页面、意外丢失鼠标捕获或点击停止语音会取消尚未发送的录音；已经发送的模型请求使用取消请求按钮中断。回答播报仍使用 Windows 本地中文语音。

服务端配置（合并到现有 `Assistant`，不要覆盖密钥及 AllowedTables）：

```json
"AudioInput": {
  "Enabled": true,
  "Protocol": "OpenAIChatCompletions"
}
```

当前开发配置已使用豆包 Endpoint 和 Model；代码不判断具体模型名称。音频通过 `IChatClient` 的 `DataContent` 转成标准 Chat Completions `input_audio: { data: "Base64", format: "wav" }`，与当前豆包接口兼容。同协议且支持音频、流式回答、工具调用的模型可通过现有 Endpoint、Model、ApiKey 配置切换。换成纯文字模型应设置 AudioInput.Enabled=false；不同协议需要增加对应 IChatClient 适配，未知 Protocol 启动时明确报错，不自动转写降级。

客户端消息新增可选 `audio: { data: "WAV文件的Base64", mediaType: "audio/wav" }`，仅允许 user 消息携带。服务端校验 WAV 头、采样参数、长度以及总量；HTTP 请求上限 8 MiB，单条最多 1,920,044 字节，同次请求音频总量最多三条满长录音。客户端携带最近十条历史消息，超出文本或音频预算时从最早消息裁剪，保留的历史语音会再次提交给模型并产生相应费用。聊天界面以“[语音消息]”显示，无转写文字。模型密钥只在服务端，录音会发送至所配置的模型供应商。客户端与服务端需要同时更新；不支持音频的旧服务端会显示提示。反向代理也需允许 8 MiB 请求体。

离线音频验证：`dotnet run --project wowBot/tests/Assistant.Audio.Tests`。覆盖 WAV 边界与格式拒绝、消息 JSON 往返，以及真实 OpenAI SDK 的 input_audio 序列化与流式响应解析；使用模拟 HTTP，不访问真实模型或麦克风。硬件录音、停止/离开页面、真实豆包回答和带语音的工具调用需在 Windows 环境联调。

## 验证

仓库根目录执行：

```powershell
dotnet build wowBot/src/Model/Model.csproj
dotnet build wowBot/wowBot.slnx
dotnet run --project wowBot/tests/Assistant.Tests
```

测试使用临时 SQLite 文件和测试 IChatClient，不连接业务数据库，不调用真实模型。覆盖动态关联/聚合/窗口查询、参数绑定、只读及表范围限制、错误恢复、结果截断、取消、图表，以及结构→SQL→结果→回答的完整工具链路。PostgreSQL 专用账号权限和真实模型需在部署环境联调。真实模型、麦克风、声音输出及图表视觉效果需要在 Windows 客户端验收。



## 助手定位

通用 AI 助手，支持普通问答、写作、编程及深入分析；拍卖行查询为可选扩展。允许基于真实数据计算、比较及明确假设的情景分析。单轮输出上限 8192 tokens。当前没有联网搜索或实时天气工具。

## 本次结构调整涉及文件

- src/Agent/Database/DatabaseAgent.Sql.cs：动态 SQL 执行及 DataTable 返回、连接/事务生命周期。
- src/Agent/Database/ReadOnlySqlPolicy.cs：集中管理 SQL 校验规则。
- src/Service/Assistant/AssistantSql.cs：提供模型工具，调用 DatabaseAgent，将 DataTable 转为 JSON 和图表。
- tests/Assistant.Tests/Program.cs：动态结果、DBNull、空结果及连接复用验证。
