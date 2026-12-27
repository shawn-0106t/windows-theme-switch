# SPEC — Windows 主题极简切换器（windows-theme-switch）

| 项目 | 内容 |
| --- | --- |
| 文档版本 | v1.6 |
| 日期 | 2026-12-27 |
| 状态 | 已确认（需求冻结基线） |
| 适用平台 | Windows 11（Windows 10 1809+ 原理兼容，非测试目标） |

## 1. 背景与目标

Windows 11 切换深色/浅色主题需要打开 `设置 > 个性化 > 颜色` 多级页面，操作繁琐。本项目提供一个**极简的手动切换 GUI**：主窗口一键完成主题切换，或从托盘菜单选择“切换主题”；托盘图标左键打开主窗口，无需打开系统设置。

项目定位为**极简工具**，与社区成熟项目 [AutoDarkMode/Windows-Auto-Night-Mode](https://github.com/AutoDarkMode/Windows-Auto-Night-Mode)（9.7k+ stars，GPL-3.0，定时调度型）形成差异化：不做定时/自动化，专注"最快的手动切换"体验。

## 2. 已确认决策

以下决策已在需求阶段确认，未经讨论不得变更：

| 决策项 | 结论 | 备注 |
| --- | --- | --- |
| 技术栈 | C# WinForms，`net10.0-windows`（.NET 10 LTS） | 与 PowerToys 同属 .NET 生态；WinForms 是唯一内置托盘（`NotifyIcon`）的 .NET GUI 框架 |
| 界面风格 | 系统原生 WinForms 标准控件 | 默认渲染、无自绘皮肤；客户端区保持原生浅色，标题栏由 DWM 跟随系统明暗 |
| 应用形态 | 主窗口 + 系统托盘常驻 | 点窗口关闭按钮 = 最小化到托盘；托盘菜单"退出"才真正结束进程 |
| 切换粒度 | 一键全切大按钮 + 两组独立开关 | 独立开关支持"系统深色 + 应用浅色"等组合 |
| 发布方式 | 框架依赖单文件 exe（几百 KB） | 运行依赖 .NET 10 Desktop Runtime；README 提供 self-contained 便携版命令 |
| 第三方依赖 | **零 NuGet 依赖** | 注册表/托盘/广播均为 .NET BCL 与 Win32 内置能力 |

调研结论备查：Windows 11 系统设置应用为 C++/WinRT + UWP XAML（闭源，系统专用路线）；微软官方开源对应物是 PowerToys **Light Switch** 模块（C#/.NET）；两者均不改变本项目的选型结论。

## 3. 功能需求（FR）

| 编号 | 需求 | 说明 |
| --- | --- | --- |
| FR-1 | 一键全切 | 主窗口大按钮，一次点击将 Windows 模式与应用模式**同时**切到深色或浅色（两者取反）。按钮文案随当前状态：同为浅色显示"切换到深色模式"，同为深色显示"切换到浅色模式"，混合状态显示"反转全部主题" |
| FR-2 | 独立开关 × 2 | 「Windows 模式」（任务栏/开始菜单/系统 UI）与「应用模式」各一组浅色/深色互斥单选，可独立设置任意组合 |
| FR-3 | 状态显示 | 主窗口实时显示两者当前状态（如 `Windows 模式：深色 ｜ 应用模式：浅色`） |
| FR-4 | 托盘常驻 | ① 关闭按钮 → 隐藏到托盘不退出；② 托盘图标**左键单击 = 显示主窗口（尽量前置，受 Windows 前台窗口规则限制）**；③ 右键菜单：显示主窗口 / 切换主题 / 修复主题 / 开机自启（toggle） / 退出（“切换主题”为托盘侧全切入口）；④ 托盘图标颜色随当前主题明暗变化（GDI+ 动态绘制，无二进制资源） |
| FR-5 | 开机自启 | 托盘菜单内 toggle 控制，写 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`，默认关闭 |
| FR-6 | 单实例 | 命名 Mutex 防双开；重复启动时激活已有实例窗口后自行退出 |
| FR-7 | `--minimized` 启动参数 | 启动直接进托盘不显示窗口（供开机自启使用） |
| FR-8 | 即时生效 | 切换后任务栏、开始菜单及支持主题的应用无需注销/重启即时生效；多屏下副屏任务栏偶发滞留为 Windows 上游 bug，以"延迟重写相同值 + 二次广播 + 任务栏窗口定向补发"缓解（机制见 6.1） |
| FR-9 | 标题栏跟随 | 本应用自身标题栏明暗随系统主题（`DWMWA_USE_IMMERSIVE_DARK_MODE`）；客户端区使用系统默认外观，不随系统深色重绘 |
| FR-10 | CLI 模式 | 无窗口执行后退出，输出 ASCII（如 `System=Dark Apps=Light`）：`--toggle` 一键全切 / `--set dark\|light` 双模式同设 / `--set-sys dark\|light`、`--set-apps dark\|light` 单模式设置 / `--repair` 重新应用当前主题（唤醒滞留任务栏，见 6.1）/ `--status` 查询状态。供脚本自动化与端到端验证使用；不受单实例限制（与已运行 GUI 实例通过广播自然同步） |
| FR-12 | 修复主题 | 托盘菜单"修复主题"与 CLI `--repair`：等值重写当前主题值（走完整广播+定向补发+reapply）+ `UpdatePerUserSystemParameters` 系统参数刷新 + 再广播。上游 bug 导致任务栏"完全冻结"（任何广播无效）时实测可唤醒；对 GUI 首切触发的 partial 滞后态效果有限（见 6.1）。正常状态下执行无视觉影响 |
| FR-11 | 紧靠托盘显示 | 主窗口启动、托盘左键、托盘"显示主窗口"与第二实例激活时，窗口定位到任务栏所在屏幕工作区靠托盘一侧的角（底部任务栏 = 托盘正上方，边距 8px）；每次显示都重新贴靠（v1.1 不记忆用户拖动位置） |

## 4. 非功能需求（NFR）

| 编号 | 需求 |
| --- | --- |
| NFR-1 | 应用本体（`src/`）零第三方 NuGet 依赖；零 license 合规风险（不复制 AutoDarkMode 等 GPL 项目代码）。单元测试工具链（xunit）仅存在于 `tests/`，不影响发布产物 |
| NFR-2 | 无需管理员权限（全部操作在 HKCU 下） |
| NFR-3 | `dotnet build` 零警告（`TreatWarningsAsErrors=true`），CI 三门禁（format / build / test）可通过 |
| NFR-4 | 冷启动到可操作 < 1 秒（框架依赖发布） |
| NFR-5 | 单实例进程常驻内存 < 30 MB（Private Bytes 口径；WorkingSet 受共享运行时页影响仅作参考） |

## 5. 非目标（Non-goals）

以下功能**明确不做**（避免范围蔓延；有需求直接用 AutoDarkMode / PowerToys Light Switch）：

- 定时切换、日出日落、环境光传感器等自动化调度
- 壁纸 / 鼠标指针 / accent color / `.theme` 文件联动
- 多语言界面、自动更新、MSIX 打包与商店分发
- Windows 10 专门适配（原理 1809+ 通用，但不做回归测试）

## 6. 技术原理

### 6.1 主题存储与切换

系统主题状态存储于当前用户注册表：

```
HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize
    SystemUsesLightTheme  (REG_DWORD)   Windows 模式：1=浅色，0=深色
    AppsUseLightTheme     (REG_DWORD)   应用模式：1=浅色，0=深色
```

写入后需广播系统设置变更通知，使 Explorer / 任务栏 / 支持的应用即时重绘：

```
SendMessageTimeout(
    HWND_BROADCAST,          // 0xFFFF
    WM_SETTINGCHANGE,        // 0x001A
    0,
    "ImmersiveColorSet",     // lParam 字符串
    SMTO_ABORTIFHUNG, 1000, &result)
```

以上即系统设置页自身的公开机制（注册表路径与广播参数均为 Windows 官方文档化行为），无未公开 API。

**多屏副任务栏缓解**（FR-8）：Windows 上游 bug 导致副屏任务栏经常不处理单次 `ImmersiveColorSet` 广播（AutoDarkMode [#1172](https://github.com/AutoDarkMode/Windows-Auto-Night-Mode/issues/1172) 同款）。每次切换在首次广播后同步执行：① 向 `Shell_TrayWnd` / `Shell_SecondaryTrayWnd`（`EnumWindows` 枚举全部实例）定向补发一次 `WM_SETTINGCHANGE`；② 延迟约 120ms 重写两个 DWORD 相同值并二次广播（等价"重新应用主题"）。全程同步完成，保证 CLI 进程退出前通知全部发出；延迟可注入（单测传 0 跳过）；延迟窗口内外部（设置页/其他实例）已写入新值时跳过重写，让位新切换。

**实测边界（2026-10-06 双屏真机，Win11 26300，详见 HANDOFF 三轮诊断）**：CLI 路径（无 GUI 实例时）16/16 稳定生效；GUI 常驻会话内**副屏自第二次切换起完全正常**（原始目标基本解决），**主屏任务栏可能滞后一拍**显示上一拍颜色；罕见的深层冻结态下连设置页官方切换路径都无效（仅重启 explorer 可恢复）。应用侧已累计证伪十一种 workaround（含子进程隔离、启动预热、PostMessage 广播等），决策为接受现状等待上游修复，"修复主题"（FR-12）作为唯一兜底保留。

### 6.2 其他机制

- **单实例**：命名 `Mutex`（`Local\` 前缀，按用户会话隔离）
- **开机自启**：`HKCU\...\Run` 写入 `"ThemeSwitcher" = "<exe路径>" --minimized`
- **暗色标题栏**：`DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE=20, ...)`，随 FR-1/FR-2 切换同步刷新
- **界面外观**：使用系统标准 WinForms 控件与默认渲染；应用以 `Application.SetColorMode(SystemColorMode.Classic)` 固定原生浅色客户端区（官方深色模式不随运行中系统主题切换），仅标题栏通过 DWM 跟随（FR-9）
- **托盘图标**：`NotifyIcon` + GDI+ 运行时绘制（半明半暗圆点，明暗随主题反转），避免在 repo 维护二进制图标资源
- **贴靠托盘**：`FindWindow("Shell_TrayWnd")` 定位任务栏所在屏幕，窗口对齐该屏工作区靠任务栏一侧的角（`TrayDocking` 纯函数计算，可单测）；`StartPosition = Manual`，每次显示重新定位

## 7. 验收标准

1. 主窗口一键全切后 1 秒内，任务栏与开始菜单完成深浅色切换；`reg query` 断言两个 DWORD 值正确
2. 独立开关可设置 4 种组合（系统×应用），`reg query` 逐一断言
3. 关闭窗口后托盘图标存在，左键单击打开主窗口，右键菜单各项功能全部可用
4. 开机自启 toggle 开/关后，`HKCU\...\Run` 键正确写入/删除
5. 二次启动不出现第二个窗口/托盘图标，已有窗口被前置
6. `--minimized` 启动无窗口，仅托盘
7. `dotnet build` / `dotnet test` / `dotnet format --verify-no-changes` 全部零错误零警告
8. 全部源码通过 code-reviewer 子代理独立审查（证伪导向）无 P0/P1 问题
9. 多屏（双显示器）下，主窗口全切 / 托盘菜单“切换主题” / CLI `--toggle` 三条切换路径，副屏任务栏与主屏同步变色（含 ≤200ms 补发延迟；真机人工确认）
10. 主窗口在启动、托盘左键、`--minimized` 后托盘"显示主窗口"、第二实例激活四种情形下均出现在任务栏托盘正上方（底部任务栏），完整可见、不出屏、不遮任务栏；150% DPI 下位置正确

## 8. 变更记录

- v1.6（2026-12-27）：NFR-3 勘误——"CI 四门禁"更正为实际执行的"三门禁"（format / build / test；锁文件冻结门禁因 `src/` 零第三方依赖未启用）；无功能性需求变更
- v1.5（2026-11-28）：目标框架升级 .NET 10 LTS（`net10.0-windows`）；主窗口改为系统原生 WinForms 标准控件（默认渲染，客户端区保持原生浅色，标题栏 DWM 跟随）；托盘左键改为显示主窗口，托盘侧全切入口改为右键菜单“切换主题”；验收 3/9/10 更新；程序版本 1.2.0
- v1.4（2026-10-06）：6.1 补 computer-use 真机验证实测边界（CLI 16/16 稳定；GUI 会话副屏自第二次起正常、主屏可能滞后一拍；深冻态官方路径也无效）；决策接受现状等待上游，不再追加 workaround
- v1.3（2026-10-06）：新增 FR-12 修复主题（托盘菜单 + CLI `--repair`）；FR-4 菜单增补"修复主题"项；FR-10 增补 `--set-sys`/`--set-apps` 单模式参数；6.1 归档上游 bug 深度诊断（GUI 首切触发 partial/冻结、两种坏状态、已证伪假说，详见 HANDOFF）
- v1.2（2026-10-06）：FR-8 增补多屏副任务栏缓解机制（延迟重写 + 二次广播 + 任务栏窗口定向补发，问题 1）；新增 FR-11 主窗口紧靠托盘显示（问题 2）；验收标准增补第 9/10 条；程序版本 1.1.0
- v1.1（2026-10-05）：FR-1 补充混合状态按钮文案"反转全部主题"；新增 FR-10 CLI 模式（端到端验证的"命令行触发"路径落地为正式功能）；NFR-1 措辞明确 xunit 仅限测试工程
- v1.0（2026-10-05）：需求冻结基线
