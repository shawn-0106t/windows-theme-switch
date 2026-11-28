using System.Runtime.InteropServices;

namespace ThemeSwitcher;

/// <summary>
/// 主窗口：系统原生控件布局——一键全切按钮 + Windows/应用模式独立单选（FR-1/2/3），
/// 关闭到托盘常驻（FR-4），标题栏明暗跟随系统模式（FR-9）。
/// </summary>
internal sealed class MainForm : Form
{
    private const string ImmersiveColorSet = "ImmersiveColorSet";
    private const int WmSettingChange = 0x001A;
    private const string DefaultHint = "关闭窗口会隐藏到系统托盘；左键托盘图标可重新打开，右键菜单可退出。";

    private readonly ThemeHelper _theme = new();
    private readonly TrayController _tray;
    private readonly Label _lblStatus = new();
    private readonly Button _btnToggleAll = new();
    private readonly RadioButton _radSystemLight = new();
    private readonly RadioButton _radSystemDark = new();
    private readonly RadioButton _radAppsLight = new();
    private readonly RadioButton _radAppsDark = new();
    private readonly Label _lblHint = new();
    private bool _startMinimized;
    private bool _exitRequested;
    private bool _hintShown;
    private bool _syncing;
    private bool _pendingSystem;
    private bool _pendingApps;
    private int _systemGeneration;
    private int _appsGeneration;
    private string? _errorText;

    public MainForm(bool startMinimized)
    {
        _startMinimized = startMinimized;
        InitializeComponent();

        _tray = new TrayController(
            showWindow: ShowAndActivate,
            toggleTheme: ToggleAllThemes,
            repairTheme: RepairTheme,
            isAutoStart: () => _theme.IsAutoStartEnabled(),
            setAutoStart: _theme.SetAutoStart,
            exitApp: RequestExit);

        _ = Handle; // 提前创建句柄：WndProc 才能收到主题广播，DWM 标题栏才可设置
        DockNearTray();
        RefreshAll();
    }

    /// <summary>按任务栏位置把窗口对齐到托盘附近（FR-11）。每次显示都重新贴靠，行为可预测。</summary>
    private void DockNearTray()
    {
        Location = TrayDocking.GetDockedLocation(Size);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // 构造期取到的 Size 可能尚未完成 DPI/字体缩放（右下锚点会溢出屏幕）；
        // Load 时缩放已结束且窗口仍不可见，此处校正无闪烁，兜住首次显示路径
        DockNearTray();
    }

    private void InitializeComponent()
    {
        SuspendLayout();

        AutoScaleMode = AutoScaleMode.Font;
        AutoScaleDimensions = new SizeF(7F, 17F);
        Text = "主题切换器";
        ClientSize = new Size(336, 300);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.Manual; // 位置由贴靠托盘逻辑接管（FR-11）
        Font = new Font("Microsoft YaHei UI", 9F);

        _lblStatus.SetBounds(16, 12, 304, 24);
        _lblStatus.TextAlign = ContentAlignment.MiddleLeft;
        _lblStatus.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);

        _btnToggleAll.SetBounds(16, 44, 304, 44);
        _btnToggleAll.TabIndex = 0;
        _btnToggleAll.Click += (_, _) => ToggleAllThemes();

        var grpSystem = new GroupBox
        {
            Text = "Windows 模式",
        };
        grpSystem.SetBounds(16, 100, 304, 66);
        grpSystem.TabIndex = 1;

        _radSystemLight.Text = "浅色";
        _radSystemLight.Location = new Point(16, 28);
        _radSystemLight.AutoSize = true;
        _radSystemLight.TabIndex = 0;
        _radSystemLight.CheckedChanged += (_, _) =>
        {
            if (!_syncing && _radSystemLight.Checked)
            {
                ApplyChange(systemLight: true, appsLight: null);
            }
        };

        _radSystemDark.Text = "深色";
        _radSystemDark.Location = new Point(140, 28);
        _radSystemDark.AutoSize = true;
        _radSystemDark.TabIndex = 1;
        _radSystemDark.CheckedChanged += (_, _) =>
        {
            if (!_syncing && _radSystemDark.Checked)
            {
                ApplyChange(systemLight: false, appsLight: null);
            }
        };

        grpSystem.Controls.AddRange([_radSystemLight, _radSystemDark]);

        var grpApps = new GroupBox
        {
            Text = "应用模式",
        };
        grpApps.SetBounds(16, 174, 304, 66);
        grpApps.TabIndex = 2;

        _radAppsLight.Text = "浅色";
        _radAppsLight.Location = new Point(16, 28);
        _radAppsLight.AutoSize = true;
        _radAppsLight.TabIndex = 0;
        _radAppsLight.CheckedChanged += (_, _) =>
        {
            if (!_syncing && _radAppsLight.Checked)
            {
                ApplyChange(systemLight: null, appsLight: true);
            }
        };

        _radAppsDark.Text = "深色";
        _radAppsDark.Location = new Point(140, 28);
        _radAppsDark.AutoSize = true;
        _radAppsDark.TabIndex = 1;
        _radAppsDark.CheckedChanged += (_, _) =>
        {
            if (!_syncing && _radAppsDark.Checked)
            {
                ApplyChange(systemLight: null, appsLight: false);
            }
        };

        grpApps.Controls.AddRange([_radAppsLight, _radAppsDark]);

        _lblHint.SetBounds(16, 248, 304, 36);
        _lblHint.ForeColor = SystemColors.GrayText;
        _lblHint.Text = DefaultHint;
        _lblHint.AutoEllipsis = true;
        _lblHint.Visible = false;

        Controls.AddRange(
        [
            _lblStatus,
            _btnToggleAll,
            grpSystem,
            grpApps,
            _lblHint,
        ]);

        ResumeLayout();
    }

    /// <summary>由激活监听线程（第二实例启动时）调用，把窗口带到前台。</summary>
    public void ShowAndActivate()
    {
        _startMinimized = false;
        DockNearTray();
        Show();
        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
    }

    // ---- 主题操作（FR-1/FR-2）----

    private void ToggleAllThemes()
    {
        ShowHintOnce();
        StartThemeChange(systemLight: null, appsLight: null, toggleAll: true);
    }

    private void ApplyChange(bool? systemLight, bool? appsLight)
    {
        ShowHintOnce();
        StartThemeChange(systemLight, appsLight, toggleAll: false);
    }

    /// <summary>
    /// 后台执行主题写入；完成后强制从注册表刷新（不依赖广播是否回到自己），
    /// 失败时回滚到真实状态并在提示区显示错误。pending 标记防止另一组在途写入期间被旧值覆盖。
    /// </summary>
    private void StartThemeChange(bool? systemLight, bool? appsLight, bool toggleAll)
    {
        bool changeSystem = toggleAll || systemLight is not null;
        bool changeApps = toggleAll || appsLight is not null;
        int systemGeneration = changeSystem ? ++_systemGeneration : _systemGeneration;
        int appsGeneration = changeApps ? ++_appsGeneration : _appsGeneration;
        if (changeSystem)
        {
            _pendingSystem = true;
        }

        if (changeApps)
        {
            _pendingApps = true;
        }

        _ = Task.Run(() =>
        {
            Exception? error = null;
            try
            {
                if (toggleAll)
                {
                    _theme.ToggleAll();
                }
                else
                {
                    _theme.SetTheme(systemLight, appsLight);
                }
            }
            catch (Exception ex)
            {
                error = ex;
            }

            try
            {
                BeginInvoke(() =>
                {
                    if (changeSystem && systemGeneration == _systemGeneration)
                    {
                        _pendingSystem = false;
                    }

                    if (changeApps && appsGeneration == _appsGeneration)
                    {
                        _pendingApps = false;
                    }

                    _errorText = error is null ? null : $"切换失败：{error.Message}";
                    RefreshAll();
                });
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
                // 句柄已释放：应用正在退出
            }
        });
    }

    /// <summary>
    /// 手动"修复主题"（FR-4 菜单项 / CLI --repair）：后台执行 RepairTheme——
    /// 等值重写+系统参数刷新+广播，唤醒因上游 bug 滞留的任务栏，正常状态下无视觉影响。
    /// </summary>
    private void RepairTheme()
    {
        _ = Task.Run(() =>
        {
            _theme.RepairTheme();
            try
            {
                BeginInvoke(RefreshAll);
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
                // 句柄已释放：应用正在退出
            }
        });
    }

    private void ShowHintOnce()
    {
        if (!_hintShown)
        {
            _hintShown = true;
            _lblHint.Visible = true;
        }
    }

    /// <summary>从注册表重读状态并刷新界面、标题栏与托盘；自身切换与外部修改共用此路径。</summary>
    private void RefreshAll()
    {
        ThemeState state = _theme.ReadState();
        bool dark = !state.SystemUsesLightTheme;

        ThemeHelper.ApplyTitleBarTheme(this, dark);
        _tray.UpdateIcon(dark);

        _lblStatus.Text =
            $"Windows 模式：{ModeName(state.SystemUsesLightTheme)}　｜　应用模式：{ModeName(state.AppsUseLightTheme)}";

        _btnToggleAll.Text = state.SystemUsesLightTheme == state.AppsUseLightTheme
            ? (state.SystemUsesLightTheme ? "切换到深色模式" : "切换到浅色模式")
            : "反转全部主题";

        _syncing = true;
        try
        {
            if (!_pendingSystem)
            {
                _radSystemLight.Checked = state.SystemUsesLightTheme;
                _radSystemDark.Checked = !state.SystemUsesLightTheme;
            }

            if (!_pendingApps)
            {
                _radAppsLight.Checked = state.AppsUseLightTheme;
                _radAppsDark.Checked = !state.AppsUseLightTheme;
            }
        }
        finally
        {
            _syncing = false;
        }

        UpdateHint();
    }

    private void UpdateHint()
    {
        if (_errorText is not null)
        {
            _lblHint.Text = _errorText;
            _lblHint.ForeColor = Color.Firebrick;
            _lblHint.Visible = true;
            return;
        }

        if (_hintShown)
        {
            _lblHint.Text = DefaultHint;
            _lblHint.ForeColor = SystemColors.GrayText;
            _lblHint.Visible = true;
        }
    }

    private static string ModeName(bool light) => light ? "浅色" : "深色";

    // ---- 托盘与退出（FR-4）----

    private void RequestExit()
    {
        _exitRequested = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exitRequested && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _tray.Dispose();
        base.OnFormClosed(e);
    }

    // ---- 外部主题变更感知：系统设置页修改后自动刷新（阶段 4）----

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmSettingChange && m.LParam != IntPtr.Zero
            && Marshal.PtrToStringAuto(m.LParam) == ImmersiveColorSet)
        {
            // 延迟到消息队列尾再刷新：广播是同步逐窗口送达的，此处 inline 执行
            // RefreshAll 会嵌套向 Explorer 发 Shell_NotifyIcon（托盘图标重绘），
            // 打断其正在进行的主题变更处理，导致任务栏（主/副屏）滞后一拍不刷新
            BeginInvoke(RefreshAll);
        }

        base.WndProc(ref m);
    }

    protected override void SetVisibleCore(bool value)
    {
        // --minimized 启动：吞掉首次显示请求，仅保持句柄（托盘/广播可用）
        if (_startMinimized && value)
        {
            value = false;
            if (!IsHandleCreated)
            {
                _ = Handle;
            }
        }

        base.SetVisibleCore(value);
    }
}
