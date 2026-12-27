| 项 | 内容 |
| --- | --- |
| 状态 | 已放弃（2026-11-28）：Quota Tray 自绘 UI 不执行；Part B（文档/CHANGELOG/仓库基线）未执行，另行安排 |
| 目标版本 | v1.2.0 |
| 关联文档 | `docs/SPEC.md`、`docs/PLAN.md`、`docs/HANDOFF.md` |
| 说明 | 一次性执行计划；UI 部分已被 .NET 10 LTS + 原生标准控件方案替代（见 `docs/SPEC.md` v1.5、`docs/PLAN.md` 阶段 8），本文件仅存档 |
| 事后注记 | 2026-12-27：CodeQL Default setup 已启用（actions / csharp / python，默认查询集，每周 schedule），当前 0 open 告警；下方"CodeQL 不启用"为当时决策记录 |

---

# Quota Tray 面板改造 + 文档 / CHANGELOG / 仓库基线

## Context

当前 `MainForm` 是标准 WinForms 控件栈：`FixedDialog` 标题栏、336×244、#0078D4 蓝色大按钮与选中按钮填充色。用户要求改成 Quota Tray 的 "quiet utility panel" 风格，并询问是否有必要切换 Tauri；随后要求更新各文档、建立 CHANGELOG，并按全局 AGENTS 基线判断远端仓库还需要补什么。

用户已确认：这是个人工具，不追求社区化完善（不做 CoC / CONTRIBUTING / issue / PR 模板，不追 community health 100%）；强调色采用 Quota Tray 灰紫；保留注册表读数。

必须保留：FR-1/2/3/4/9/11、CLI、托盘、单实例、零 NuGet（NFR-1）、`TreatWarningsAsErrors`、`WndProc` 的 `BeginInvoke(RefreshAll)` 自刷新、`verify-gui-path.ps1` / `verify-repair.ps1` 的 GUI 按钮点击路径。

## 远端仓库检查（2026-11-27）

| 项 | 现状 | 处理 |
| --- | --- | --- |
| Community health | 57%（缺 CoC / CONTRIBUTING / issue / PR 模板） | **不补**；个人工具，接受该分数 |
| Branch protection | `main`：strict + required `build-test` | 保持，不动 |
| Dependabot | nuget + github-actions weekly；alerts 与 security updates 已开 | 保持，不动 |
| Secret scanning | secret scanning + push protection 已开；gitleaks pin 8.29.1 | 保持，不动 |
| CodeQL | not configured | **不启用**（可选基线；个人工具，gitleaks + 零警告构建已覆盖主要风险） |
| Release | v1.1.0；workflow 用 `--generate-notes` | 改为优先提取 `CHANGELOG.md` 的 `## [<version>]` 段，缺失时回退 generate-notes |
| README | 中文单语 | 英文主文件 + `README.zh-CN.md`（英文权威） |
| CHANGELOG | 不存在 | 新增 `CHANGELOG.md` + `CHANGELOG.zh-CN.md` |
| SPEC/PLAN/HANDOFF/AGENTS | 中文 | 更新内容，仍以中文为内部文档；不为 SPEC 加英文 companion（个人工具） |
| Repo description / topics | `a theme switch tool for windows11`；topics 为空 | 更新英文一句话描述 + topics（低成本元数据） |
| Lock file | 无；CI 明确说明不做锁文件门禁 | **维持不加**：src 零依赖，tests 仅 xunit 工具链且由 Dependabot 管理；避免为个人工具增加锁文件维护 |
| 代码注释 / commit 语言 | 中文 | 维持中文（与项目现有 AGENTS 一致；不按 “global-facing public repo 全英文” 执行） |

## Tauri 评估（结论：不切换）

| 维度 | 现状 WinForms | Tauri 2 重写 |
| --- | --- | --- |
| 平台收益 | 无（本来就只支持 Windows） | 跨平台，但 HKCU / `Shell_TrayWnd` / `ImmersiveColorSet` 全是 Windows-only |
| 依赖 | BCL + Win32 P/Invoke，零 NuGet | Rust + WebView2 + `windows`/`winreg`/single-instance/autostart 等 crates + Node 工具链 |
| NFR-5 常驻 <30 MB | 满足 | WebView2 多进程（浏览器/GPU helper），通常超过该量级 |
| NFR-4 冷启动 <1s | 满足 | WebView2 初始化会吃掉一部分预算 |
| 回归风险 | 无 | 广播时序、重复/重入、单实例激活顺序等 HANDOFF 三轮诊断成果全部要在 Rust 里重验 |
| UI 迭代 | GDI+ 自绘 | CSS 更顺手，但本面板只有 1 张卡 + 6 个控件 |

这次改造的难点是设计纪律（一个色、hairline、字号层级、真实读数），不是渲染器；GDI+ 足以实现。切换 Tauri 会重写全部已验证的 Win32 逻辑并违反 NFR-1/4/5 与 SPEC §2 的已确认技术栈。只有面板未来变成多页/滚动长内容/复杂图表动画，或需要跨平台分发时，才作为独立版本重写考虑。

## 设计计划（已过 anti-patterns 自检）

- **视觉参考**：`docs/quota-tray-panel-demo.html`（2026-11-27 制作的单文件交互预览；light/dark/窄宽截图、WCAG 对比度与四态交互均已验证）。
- **Style anchor**：`case-quota-tray-panel.md`，按原生 WinForms 适配（交互与视觉纪律保留，像素级 CSS 细节不照搬）。
- **色板**（Quota Tray 灰紫；两套 token ladder，所有颜色只在此声明）：

  | token | Light | Dark | 角色 |
  | --- | --- | --- | --- |
  | paper | `#FBFAF9` | `#181817` | 卡片底，唯一不透明面 |
  | ink-1 | `#000000E6` | `#FFFFFFD6` | 读数、值、按钮文字 |
  | ink-2 | `#00000099` | `#FFFFFF8F` | 微标签、时间戳、mono 标识符、关闭图标 |
  | hair | `#00000021` | `#FFFFFF1F` | 分隔线、ghost 按钮描边 |
  | hair-soft | `#00000012` | `#FFFFFF12` | hover 底、segmented track 底 |
  | seg-track | `#F1F0EC` | `#262624` | 分段控件轨道 |
  | seg-on | `#FFFFFF` | `#3A3A37` | 选中格填充 |
  | seg-ring | `#7D61A6` | `#9D88BC` | 选中格描边（选择角色） |
  | accent | `#8C74B1` | `#9D88BC` | 仅托盘图标圆环（身份标记，固定用 Light 值以兼容两种任务栏） |

- **强调色角色**：面板内只有“选择”（segmented 选中格描边）；托盘图标圆环是身份标记。不做填充按钮、不做标题着色、不做 switch 着色、不做 hover 发光。没有第二个语义色（暂无失败态 UI）。
- **字体角色**：Microsoft YaHei UI = 功能层（读数、标签、按钮）；Consolas = 仅注册表原始标识符（mono 的合法用途）。数字右对齐，不引入等宽字体“装技术感”。
- **字号层级**：读数 30px/600（约 22.5pt）；微标签 10px/500 ink-2（CJK 不做 uppercase，保留层级与字距）；数据行 12px/400 label + 13px/600 value；header 13px/500 + 11px 时间戳；按钮 11.5px/500。
- **布局**：368px 宽单卡片；16px 内边距；纵向自上而下 = header（品牌 / 同步时间 / 关闭）→ hairline → Windows 模式组（微标签 + 30px 读数 + 右侧 [浅色|深色] 分段控件）→ hairline → 应用模式组 → hairline → 全切 ghost 按钮 → hairline → 注册表组（两条 `SystemUsesLightTheme` / `AppsUseLightTheme` 读数）→ 底部 14px。总高约 358px，由 metrics 计算而非硬编码。底部锚定沿用 `TrayDocking`。
- **签名元素**：**“读数就是系统状态”**——每个组的 30px 状态词由右侧分段控件选择，面板底部再用两行原始 DWORD 把同一状态读回来；所有 hairline 都分隔两个事实，没有装饰轴。
- **圆角族**：卡片交给 DWM 系统圆角（Win11 约 8px），控件 6，图标按钮 4，hairline 1；不硬编码 12px。理由：`UpdateLayeredWindow` 逐像素透明窗口无法可靠承载原生 Button 子窗口，会牺牲键盘、UIA 与现有验证脚本的 `BM_CLICK` 路径；原生窗口的 8px 系统圆角是等价的“宿主语法”。
- **网格**：单层基础网格（16px 边距、20/40px 行高、12px 组间距），没有 expressive grid；工具面板不需要第二层。
- **明确不做**：图表/进度条（本应用没有可度量的 usage）、每行图标、强调色填充、渐变、阴影光晕、动画、外部字体/图片、托盘菜单重绘（保持 OS 原生 chrome）。
- **自检**：删掉注册表读数会丢失“真实读数”层，删掉大读数会丢失唯一的字号对比，删掉分段控件的描边会让选中态只剩 1.1:1 的填充差——每个元素都有信息职责；方案只适配“两个二元主题状态 + DWORD 回读”这一个内容，换内容即不成立。

## Key changes

### Part A — UI 改造

1. **新增 `src/ThemeSwitcher/Ui/PanelPalette.cs`**：`Light` / `Dark` 两套 token（上表），不声明任何视图内局部颜色。
2. **新增 `src/ThemeSwitcher/Ui/PanelButton.cs`**：`Button` 子类（`ControlStyles.UserPaint`），三种外观：分段格、ghost 全切按钮、关闭图标。自绘 hover / focus / selected 环；保留原生 `WindowsForms10.BUTTON*` 窗口类，键盘、UIA、`BM_CLICK` 与现有脚本兼容。分段格设 `AccessibleRole.RadioButton` 并补全 `AccessibleName`（含组名）。
3. **重写 `src/ThemeSwitcher/MainForm.cs`**：
   - 无边框卡片：`FormBorderStyle.None`、`AutoScaleMode.None`、按 `DeviceDpi/96` 计算布局与字号、`StartPosition.Manual`、`Text = "主题切换器"`（脚本靠窗口标题查找）、保留 `OnLoad` 再贴靠。
   - DWM：`DWMWA_WINDOW_CORNER_PREFERENCE = ROUND`；`DWMWA_USE_IMMERSIVE_DARK_MODE` 随系统明暗；尝试 `CS_DROPSHADOW`，若呈硬方环则去掉（hairline 已足够界定卡片）。
   - 绘制：paper 底、1px 卡片 hairline、header、4 条分隔 hairline、微标签、30px 读数、注册表两行；`DoubleBuffered` + `OptimizedDoubleBuffer`。
   - 控件：4 个分段格、1 个全切按钮、1 个关闭按钮；`RefreshAll` 统一刷新色板、读数、选中态、时间戳、注册表值、托盘图标；`Esc` 与关闭按钮 = 隐藏到托盘；保留 `OnFormClosing` 隐藏逻辑、`WndProc` 的 `BeginInvoke(RefreshAll)`、`SetVisibleCore` 的 `--minimized` 路径；每次显示与 DPI 变化重新贴靠。
   - 移除旧的状态行、提示 label、`MarkSelected` 填充式高亮。
4. **`ThemeHelper`**：删除已无标题栏可用的 `ApplyTitleBarTheme` 及 `DWMWA_USE_IMMERSIVE_DARK_MODE` 调用（DWM 属性移到窗体侧）；保留全部注册表/广播逻辑不动。
5. **`TrayController`**：圆环颜色改为 `PanelPalette.Light.Accent`（#8C74B1，对浅/深任务栏均 ≥3:1）；`GetHicon`/`DestroyIcon` 配对不变。
6. **新增 `tests/ThemeSwitcher.Tests/PanelPaletteTests.cs`**：脚本化对比度门禁（先做 alpha 合成再算 WCAG ratio）：ink-1/ink-2 vs paper ≥4.5、seg-ring vs seg-track ≥3、accent vs 两种任务栏填充 ≥3；并断言“仅靠 seg-on 填充 vs track <3”，锁死“必须描边”的设计约束。
7. **不新增任何依赖**。

### Part B — 文档、CHANGELOG 与仓库配置

1. **`README.md`**：改为英文主文件（顶部 `English | [中文](README.zh-CN.md)`），更新新面板描述、功能、Esc/关闭行为、构建/发布、CLI、已知限制；发布小节加入“tag 前把 `CHANGELOG` 的 `[Unreleased]` 改名为 `[x.y.z] - 日期`”的步骤。
2. **新增 `README.zh-CN.md`**：现中文 README 迁移 + 同步更新；顶部 `[English](README.md) | 中文`，注明英文版为权威版本。
3. **新增 `CHANGELOG.md`**（英文，Keep a Changelog / SemVer）与 **`CHANGELOG.zh-CN.md`**（中文对照，顶部互链、英文权威）：
   - `## [Unreleased]`：Quota Tray 面板、灰紫强调色、注册表读数、对比度测试、README/CHANGELOG 双语。
   - `## [1.1.0] - 2026-10-06`：副屏任务栏缓解、贴靠托盘、修复主题 / `--repair`、CLI 单模式参数、GUI 后台切换、150% DPI 贴靠修复。
   - `## [1.0.0] - 2026-10-05`：初始版本（一键全切、独立开关、托盘、自启、单实例、CLI、标题栏跟随）。
4. **`docs/SPEC.md` → v1.5（2026-11-27）**：
   - §2 决策表增加“界面风格：Quota Tray quiet utility panel（无边框单卡片、一个强调色、两套明暗 token）”。
   - FR-1 “大按钮”改为“面板全切按钮”；FR-3 改为“两组 30px 读数 + 底部注册表 DWORD 回读”；FR-9 改为“面板明暗随系统模式（无标题栏）”；FR-11 的“主窗口”改为“面板”（贴靠行为不变）。
   - 新增 NFR-6：视觉/可访问性门禁（强调色仅选中态与托盘图标；正文/标签 ≥4.5:1；非文本选中态 ≥3:1；`PanelPaletteTests` 校验；Tab/Space/Enter/Esc）。
   - §6.2 “暗色标题栏”改为面板明暗 + DWM chrome；§7 增加面板视觉/键盘验收；§8 增加 v1.5 变更记录。
5. **`docs/PLAN.md`**：项目结构加入 `Ui/`、`CHANGELOG*`、`README.zh-CN.md`；新增“阶段 8：v1.2 Quota Tray 面板 + 文档基线（2026-11-27）”，记录 Tauri 不切换、社区化从简、锁文件/CodeQL 不启用；增加 M7 里程碑。
6. **`docs/HANDOFF.md`**：顶部加一条 v1.2 说明——主窗口改为无边框卡片，问题 1/2 的贴靠、广播、`BeginInvoke` 逻辑未变；代码索引行号可能漂移；上游 bug 决策不变。
7. **`AGENTS.md`**：
   - 必读文档表加入 `CHANGELOG.md`/`CHANGELOG.zh-CN.md`（release notes 来源）与双语 README。
   - 项目结构加入 `Ui/PanelPalette.cs`、`Ui/PanelButton.cs`、`CHANGELOG*`。
   - 常用命令的“11+ 单测”改为“单测（含视觉对比度门禁）”。
   - 已知坑新增：自绘按钮必须保留原生 `WindowsForms10.BUTTON*` 类（验证脚本靠最大 BUTTON + `BM_CLICK`）；强调色只允许出现在选中环与托盘图标；改 token 必须跑 `PanelPaletteTests`；DWM 圆角在 Win10 失败时退化为直角，不要为此引入 layered window；UI 改动后必须真实窗口截图自检。
   - 文档约定：行为/视觉变更同步 SPEC + README 双语 + CHANGELOG 双语；release 前把 Unreleased 改为版本段。
8. **`.github/workflows/release.yml`**：在 `Create draft release` 前增加“从 CHANGELOG 提取当前版本段”的 PowerShell 步骤；命中则 `gh release create --notes-file`，未命中回退 `--generate-notes`；保持草稿 + 人工润色。workflow 注释仍用中文，与现有文件一致。
9. **远端元数据**：`gh repo edit` 更新 description 为 “A minimal Windows 11 light/dark theme switcher with tray access”，追加 topics（windows-11 / theme-switcher / dark-mode / light-mode / winforms / dotnet / tray-app）。
10. **明确不做**：CoC、CONTRIBUTING、issue/PR 模板、CodeQL、锁文件门禁、SPEC 英文 companion、代码注释/commit 全英文化。community health 维持 57%，作为个人工具的已接受状态。

## Verification

- `dotnet build` 零警告；`dotnet test`（现有 + `PanelPaletteTests`）；`dotnet format --verify-no-changes`。
- `pwsh scripts/e2e-verify.ps1`：真实切换主题并恢复。
- `pwsh scripts/verify-gui-path.ps1 -Rounds 1`（必要时 2）：确认脚本仍能找到最大的 `WindowsForms10.BUTTON*` 并通过 `BM_CLICK` 触发全切；结束后恢复原主题。
- 截图自检（原生窗口版，替代 headless-shot）：临时 PowerShell 脚本启动 Debug 构建，按窗口 rect 截取 light / dark / mixed 三种状态（100% DPI；若可切换再补 150%），用 ReadMediaFile 逐张检查：圆角与 hairline、读数与分段控件光学对齐、注册表行不截断、没有硬方环阴影、无 CJK 孤字。用完删除临时脚本与截图。
- 交互手测：Tab 顺序 6 个控件、Space/Enter、Esc、关闭到托盘、二次启动激活、`--minimized`、托盘图标随明暗更新、4 种状态组合与注册表一致。
- 文档校验：README/CHANGELOG 顶部互链与“英文权威”声明；`git diff --check`；release notes 提取逻辑用临时 `CHANGELOG` fixture 本地跑一遍并删除 fixture。
- 远端校验：`gh repo view --json description,repositoryTopics`；`gh api repos/shawn-0106t/windows-theme-switch/community/profile --jq .health_percentage`（预期仍为 57%，已接受）。
- 结束前 `git status`，删除本次验证产生的截图/临时文件。

## Assumptions

- 无边框卡片替换标题栏；关闭按钮与 Esc 隐藏到托盘，不做“点到别处自动隐藏”（行为更可预测，也避免与托盘左键全切冲突）。
- 保留注册表读数（用户选择）；灰紫强调色（用户选择），托盘图标圆环同步改为 #8C74B1。
- 视觉目标为 Windows 11；Win10 上 DWM 圆角属性失败时退化为直角卡片，布局与色板不变。
- 卡片圆角采用 DWM 系统圆角而非 case 的 12px + 28px 透明阴影边距；这是原生窗口 + 原生 Button 的取舍，其余 quota-tray 纪律全部保留。
- 个人工具定位：README/CHANGELOG 双语，但 SPEC/PLAN/HANDOFF/AGENTS、代码注释与 commit message 维持中文；不补社区文件、CodeQL、锁文件；community health 57% 接受。
- 本次不发布、不打 tag；仅 bump csproj `<Version>` 到 1.2.0，CHANGELOG 保持 `[Unreleased]`，发版时再改名。
