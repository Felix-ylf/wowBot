# wowBot 界面设计稿

本目录是根据现有 WPF 界面制作的独立交互预览，不会连接游戏、发送按键或采集音频。

## Figma

- [新增设定入口 · 工具库](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=19-10)
- [设定弹窗 · 中文](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=24-10)
- [设定弹窗 · English](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=28-10)
- [工具库首页 · 机器人品牌图标](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=30-10)
- [工具库首页 · 原稿](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=13-10)
- [无人值守钓鱼 · 待机](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=14-10)
- [音频校准](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=15-10)
- [无人值守钓鱼 · 运行中](https://www.figma.com/design/147fHN8DhXkPaNlivlZHeL?node-id=16-10)

原有四个页面组成工具库和钓鱼工作区的完整设计稿。文件最初的 Page 1 中保留了搭建中的首页和两个空画板，因 Starter 账号的 use_figma 编辑额度耗尽，未能进一步整理。最终稿通过网页导入补齐，保留可编辑文字与图层；尚未建立 Figma 原型连线和完整本地组件库。

设定补充稿以 19:10（入口）、24:10（中文弹窗）、28:10（英文弹窗）为准。导入器省略绝对定位弹窗，因此最终采用独立弹窗画板。20:10、21:10、23:10、25:10 是导入过程的中间版本，因编辑额度限制尚未清理；请使用上面的最终链接。

机器人品牌补充稿以 30:10 为准；旧画板保留原始品牌图标供对照。程序顶栏和交互预览的所有页面已共用 RobotOutline 品牌标识；钓鱼工具继续使用 Fish。预览新增 wowbot-mark.svg 作为标签页图标。

交互预览现已加入明亮 / 暗色主题，工具库、钓鱼工作区和设定弹窗都能即时切换。Figma 中现有画板仍是暗色版本；本次 Figma MCP 返回 Starter 额度已用尽，且当前账号为 View 席位，因此无法写入新画板。

## 预览

运行 `node docs/design/server.cjs`，访问 `http://127.0.0.1:4173/`。

- `?view=home`：工具库首页。
- `?view=run`：钓鱼待机工作区。
- `?view=audio`：音频校准。
- `?view=running`：运行中状态示例。
- `?view=home&panel=settings`：打开设定弹窗。
- `?view=home&panel=settings&lang=en`：英文设定预览。
- `?view=home&theme=light` / `?view=home&theme=dark`：对比工具库的明亮 / 暗色主题。
- `?view=home&panel=settings&theme=light` / `?view=home&panel=settings&theme=dark`：对比设定弹窗中的主题选择。

左侧导航底部新增齿轮“设定”，放在“数据目录”下方、版本号上方，各个工具页面均可进入。弹窗提供中文和 English 两个选项，切换即时应用到整个预览，并以 `wowbot-display-language` 保存到浏览器；支持 Escape 关闭、焦点限制在弹窗内、关闭后返回入口。`lang` 查询参数用于设计对比，可覆盖已保存的偏好。主题选项以并排预览卡展示明亮和暗色的页面层次，切换即时应用到所有页面，并以 `wowbot-display-theme` 保存；`theme` 查询参数可固定预览主题。

界面支持页面切换、修改设置、开始/停止的状态切换、监听/录样的反馈演示。页面右上角标明了示例数据。界面数据、按键与监听状态均为设计演示；不会触发实际游戏行为。

## 设计决策

1. **先选工具，再进入工作区**：wowBot 的品牌定位由单一钓鱼助手改成工具库。独立工具卡片形成新增功能的统一入口。
2. **全局导航和工具内部导航分开**：左侧保留工具库与已添加工具；运行控制、音频校准是钓鱼内部页签。
3. **先呈现准备状态，再呈现日志**：将游戏窗口、声音样本、按键配置合并为启动准备区；工作状态直接展示“等待开始 / 等待咬钩”。
4. **主要操作固定在底部**：开始、停止、保存与本次计数集中在同一操作条；运行中高亮停止，并演示锁定配置。
5. **校准保留现有功能**：开始/停止监听、最近 2 秒样本、F10 录样、系统电平、匹配度、样本状态与数据目录。三步指南放在右侧，避免占据操作区。
6. **明暗主题共用品牌色**：暗色背景 #14161D、面板 #1D202A、淡紫主色 #A7B8FF；明亮背景 #F4F6FC、白色面板、柔紫主色 #6B62B4。两套都保留薄荷绿状态色，并让品牌图标、选中项和主要操作使用同一紫色系。wowBot 品牌标识使用 MaterialDesignThemes.Wpf 的 RobotOutline；钓鱼工具仍用 Fish 图标，区分全局工具库和具体功能。
7. **字体**：本地预览优先 Noto Sans SC，其次 Microsoft YaHei UI。Figma MCP 运行环境没有 YaHei，因此最初直接绘制部分用 Noto Sans SC；完整导入画面的中文字体采用浏览器实际回退结果。

## 已验证

- 工具库进入钓鱼工作区，切换到音频页并返回。
- 开始 / 停止状态、参数锁定、全局运行标记。
- 开始监听后可录样、录制后反馈。
- 三个主要页面的可视布局，修正音频页底部内容溢出。
- JavaScript 语法检查。
- Figma 返回四次导入成功及对应画板链接。
- 设定入口打开与完成关闭、中英文即时切换、跨页面保留语言；英文音频页无内容溢出。
- 明亮 / 暗色即时切换、跨页面主题一致、刷新后保留主题偏好及 `theme` 参数预览。
- Figma 设定入口与中英文独立弹窗已导入，并逐一检查实际画布。

设计稿现已落地到 WPF 应用：工具库与侧栏、钓鱼内部页签、准备检查、运行监控与固定操作栏、音频校准、设定弹窗、中英文和明暗主题均已接入真实业务状态。准备检查不会采用预览中的示例数据；运行中锁定参数与音频样本，跨页保持任务，显示偏好立即应用并保存。

实现时已尝试读取最终 Figma 画板，但 `get_design_context` 返回 Starter 调用额度用尽，因此使用本目录中用于导入相同画板的 HTML/CSS/交互源码和保存的参考图适配 WPF。Prism 冒烟检查覆盖导航、锁定、音频绑定、快捷键路由与偏好保存，并支持导出实际 WPF 渲染截图。

Figma 导入稿仍需在后续获得编辑额度后整理页面名、删除初稿空画板、绑定本地组件和建立原型连线。
