using AmazonMusicSmtc.Localization;
using AmazonMusicSmtc.UI;
using Windows.Media;
using Windows.Media.Control;

namespace AmazonMusicSmtc;

internal static class Program
{
    /// <summary>
    /// The app name as users see it. Must match DisplayName in pkg\AppxManifest.xml.
    /// Release assets use the same name without spaces - see tools\pack-release.ps1.
    /// "AmazonMusic" is one word on purpose so that media tools filtering by app-name
    /// substring do not match an "Amazon Music" rule against this bridge.
    /// </summary>
    internal const string AppName = "AmazonMusic SMTC Bridge";

    [STAThread]
    private static void Main()
    {
        using var single = new Mutex(true, @"Local\AmazonMusicSmtc.SingleInstance", out var isOwner);
        if (!isOwner)
        {
            Log.Write("another instance already owns the single-instance mutex; exiting");
            return;
        }

        Log.Write("=== process start ===");

        try
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new BridgeForm());
        }
        catch (Exception ex)
        {
            Log.Write($"!! fatal: {ex}");
            throw;
        }
    }
}

/// <summary>
/// Hidden host window. SMTC is acquired per-HWND, so the bridge needs a real
/// window even though it never shows one during normal operation.
/// </summary>
internal sealed class BridgeForm : Form
{
    /// <summary>
    /// How long a manual restart is given before the process watcher is allowed to
    /// call Amazon Music gone. Covers the measured ~13s replacement with room to
    /// spare, while bounding how long stale metadata can survive a failed attempt.
    /// </summary>
    private static readonly TimeSpan ManualRelaunchGrace = TimeSpan.FromSeconds(45);

    /// <summary>
    /// Minimum gap between session re-registrations. Amazon Music can briefly take
    /// the current-session slot on a track change; rebuilding on every event would
    /// turn that into a visible loop.
    /// </summary>
    private static readonly TimeSpan SessionReassertCooldown = TimeSpan.FromSeconds(10);

    private readonly DarkLogBox _log;
    private readonly Label _logTitle;
    private readonly Label _logHint;
    private readonly NotifyIcon _tray;
    private readonly Settings _settings;
    private readonly ToolStripMenuItem[] _sourceItems;
    private readonly AmazonProcessWatcher _processes;
    private readonly SemaphoreSlim _publishGate = new(1, 1);

    private readonly ToolStripMenuItem _showLogItem;
    private readonly ToolStripMenuItem _sourceMenu;
    private readonly ToolStripMenuItem _restartItem;
    private readonly ToolStripMenuItem _relaunchItem;
    private readonly ToolStripMenuItem _sessionPriorityItem;
    private readonly ToolStripMenuItem _removeNotificationsItem;
    private readonly ToolStripMenuItem _suppressBannerItem;
    private readonly ToolStripMenuItem _saveArtworkItem;
    private readonly ToolStripMenuItem _languageMenu;
    private readonly ToolStripMenuItem _englishItem;
    private readonly ToolStripMenuItem _japaneseItem;
    private readonly ToolStripMenuItem _exitItem;

    private AmazonSessionWatcher _amazon = null!;
    private ArtworkProvider _artwork = null!;
    private AmazonMusicMonitor _monitor = null!;
    private CdpWatcher? _cdp;
    private NotificationWatcher? _notifications;
    private SmtcPublisher? _publisher;
    private System.Windows.Forms.Timer? _timelineTimer;
    private System.Windows.Forms.Timer? _monitorTimer;

    private TrackInfo? _currentTrack;
    private bool _initialized;
    private bool _exiting;
    private bool _polling;
    private bool _connecting;
    private bool _reasserting;
    private bool _publishing;
    private DateTime _lastSessionReassertUtc = DateTime.MinValue;

    /// <summary>
    /// Whether the notification listener actually has permission. Distinct from
    /// <c>_notifications is not null</c>, which only means construction was
    /// attempted - access can still be denied. Gates
    /// <see cref="ApplyBannerSuppression"/> so the banner is never turned off
    /// without the removal side that is supposed to keep the Action Center clean.
    /// </summary>
    private bool _notificationsAllowed;

    private bool UsesCdp => _settings.MetadataSource is MetadataSource.Auto or MetadataSource.Cdp;

    private bool UsesNotifications => _settings.MetadataSource is MetadataSource.Auto or MetadataSource.Notification;

    public BridgeForm()
    {
        // Every size below is written for 96 DPI. Declaring that lets WinForms scale
        // the window, paddings and fixed row heights together with the fonts, which
        // already grow with the system DPI on their own.
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;

        Text = Program.AppName;
        ClientSize = new Size(1000, 620);
        // A normal taskbar window: the log can be minimised and restored like
        // anything else. It simply starts hidden - see SetVisibleCore.
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 460);
        BackColor = Theme.Background;

        _settings = Settings.Load();
        Strings.Apply(_settings.EffectiveLanguage);

        _logTitle = new Label
        {
            Text = Strings.LogTitle,
            Dock = DockStyle.Fill,
            Font = Theme.CaptionFont,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.LogBackground,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = Padding.Empty,
        };

        _log = new DarkLogBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 0),
            AccessibleName = Strings.LogTitle,
        };

        var cardLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.LogBackground,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
        };
        cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        cardLayout.Controls.Add(_logTitle, 0, 0);
        cardLayout.Controls.Add(_log, 0, 1);

        var card = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            FillColor = Theme.LogBackground,
            StrokeColor = Theme.BorderSoft,
            CornerRadius = 12,
            Padding = new Padding(16, 12, 16, 16),
        };
        card.Controls.Add(cardLayout);

        _logHint = new Label
        {
            Text = Strings.LogHint,
            Dock = DockStyle.Bottom,
            Height = 30,
            Font = Theme.BodyFont,
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Background,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        var content = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Background,
            Padding = new Padding(20, 12, 20, 16),
        };
        content.Controls.Add(card);
        content.Controls.Add(_logHint);
        Controls.Add(content);

        // Built here rather than in InitializeAsync so PublishTrack can never see a
        // null gate. It reports "not running" until the first poll, which is the
        // safe direction to be wrong in.
        _processes = new AmazonProcessWatcher(Write, PostToUi);

        var menuRenderer = new DarkMenuRenderer();
        ToolStripManager.Renderer = menuRenderer;

        var menu = new ContextMenuStrip
        {
            Renderer = menuRenderer,
            BackColor = Theme.Surface,
            ForeColor = Theme.Text,
            Font = Theme.BodyFont,
            ShowImageMargin = false,
            ShowCheckMargin = true,
            ShowItemToolTips = true,
            Padding = new Padding(4, 6, 4, 6),
        };

        _showLogItem = new ToolStripMenuItem(Strings.ShowLog);
        _showLogItem.Click += (_, _) => ShowLog();
        menu.Items.Add(_showLogItem);
        menu.Items.Add(new ToolStripSeparator());

        _sourceItems =
        [
            SourceItem(MetadataSource.Auto, Strings.SourceAuto, Strings.SourceAutoTip),
            SourceItem(MetadataSource.Cdp, Strings.SourceCdp, Strings.SourceCdpTip),
            SourceItem(MetadataSource.Notification, Strings.SourceNotification, Strings.SourceNotificationTip),
        ];

        _sourceMenu = new ToolStripMenuItem(Strings.SourceMenu);
        _sourceMenu.DropDownItems.AddRange(_sourceItems);
        menu.Items.Add(_sourceMenu);

        _restartItem = new ToolStripMenuItem(Strings.RestartWithDebugPort);
        _restartItem.Click += (_, _) => RestartAmazonMusic();
        menu.Items.Add(_restartItem);

        _relaunchItem = Toggle(
            Strings.AlwaysRunWithDebugPort,
            Strings.AlwaysRunWithDebugPortTip,
            _settings.AutoRelaunchAmazonMusic,
            value =>
            {
                _settings.AutoRelaunchAmazonMusic = value;
                ApplySourceSetting();
            });
        menu.Items.Add(_relaunchItem);

        _sessionPriorityItem = Toggle(
            Strings.SessionPriority,
            Strings.SessionPriorityTip,
            _settings.SessionPriority,
            value =>
            {
                _settings.SessionPriority = value;
                Write($"session priority: {(value ? "on" : "off")}");

                if (value)
                {
                    _lastSessionReassertUtc = DateTime.MinValue;
                    _ = ReassertCurrentSessionIfNeededAsync();
                }
            });
        menu.Items.Add(_sessionPriorityItem);

        menu.Items.Add(new ToolStripSeparator());

        _removeNotificationsItem = Toggle(
            Strings.RemoveTrackChangeNotifications,
            Strings.RemoveTrackChangeNotificationsTip,
            _settings.RemoveNotificationsAfterProcessing,
            value =>
            {
                _settings.RemoveNotificationsAfterProcessing = value;
                if (_notifications is not null)
                {
                    _notifications.RemoveAfterProcessing = value;
                    if (value)
                        _ = _notifications.SweepAsync();
                }

                ApplyBannerSuppression();
            });
        menu.Items.Add(_removeNotificationsItem);

        _suppressBannerItem = Toggle(
            Strings.SuppressNotificationBanner,
            Strings.SuppressNotificationBannerTip,
            _settings.SuppressNotificationBanner,
            value =>
            {
                _settings.SuppressNotificationBanner = value;
                ApplyBannerSuppression();
            });
        menu.Items.Add(_suppressBannerItem);

        _saveArtworkItem = Toggle(
            Strings.SaveArtworkOffline,
            Strings.SaveArtworkOfflineTip,
            _settings.KeepArtworkCache,
            value =>
            {
                _settings.KeepArtworkCache = value;
                if (_artwork is not null)
                    _artwork.KeepCache = value;
            });
        menu.Items.Add(_saveArtworkItem);

        menu.Items.Add(new ToolStripSeparator());

        _languageMenu = new ToolStripMenuItem(Strings.LanguageMenu);
        _englishItem = LanguageItem(UiLanguage.English, "English");
        _japaneseItem = LanguageItem(UiLanguage.Japanese, "日本語");
        _languageMenu.DropDownItems.Add(_englishItem);
        _languageMenu.DropDownItems.Add(_japaneseItem);
        menu.Items.Add(_languageMenu);

        ApplyDropDownTheme(_sourceMenu.DropDown, menuRenderer);
        ApplyDropDownTheme(_languageMenu.DropDown, menuRenderer);

        menu.Items.Add(new ToolStripSeparator());
        _exitItem = new ToolStripMenuItem(Strings.Exit);
        _exitItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(_exitItem);

        UpdateSourceChecks();
        UpdateLanguageChecks();

        var icon = LoadAppIcon();
        Icon = icon;

        _tray = new NotifyIcon
        {
            Icon = icon,
            Text = Program.AppName,
            Visible = true,
            ContextMenuStrip = menu,
        };
        _tray.DoubleClick += (_, _) => ShowLog();

        Log.LineWritten += AppendToView;
        FormClosing += OnFormClosing;
    }

    private ToolStripMenuItem SourceItem(MetadataSource source, string text, string tooltip)
    {
        var item = new ToolStripMenuItem(text) { Tag = source, ToolTipText = tooltip };
        item.Click += (_, _) =>
        {
            if (_settings.MetadataSource == source)
                return;

            _settings.MetadataSource = source;
            _settings.Save();
            UpdateSourceChecks();
            ApplySourceSetting();
            Write($"metadata source: {source}");
        };

        return item;
    }

    private void UpdateSourceChecks()
    {
        foreach (var item in _sourceItems)
            item.Checked = (MetadataSource)item.Tag! == _settings.MetadataSource;
    }

    private ToolStripMenuItem LanguageItem(UiLanguage language, string text)
    {
        var item = new ToolStripMenuItem(text) { Tag = language };
        item.Click += (_, _) =>
        {
            // Comparing the saved choice, not the effective one: picking the language
            // that is already shown via the OS still pins it.
            if (_settings.Language == language)
                return;

            _settings.Language = language;
            _settings.Save();
            Strings.Apply(language);
            ApplyLanguage();
            UpdateLanguageChecks();
            Write($"ui language: {language}");
        };

        return item;
    }

    private void UpdateLanguageChecks()
    {
        _englishItem.Checked = _settings.EffectiveLanguage == UiLanguage.English;
        _japaneseItem.Checked = _settings.EffectiveLanguage == UiLanguage.Japanese;
    }

    private void ApplyLanguage()
    {
        _logTitle.Text = Strings.LogTitle;
        _logHint.Text = Strings.LogHint;
        _log.AccessibleName = Strings.LogTitle;

        _showLogItem.Text = Strings.ShowLog;
        _sourceMenu.Text = Strings.SourceMenu;
        _restartItem.Text = Strings.RestartWithDebugPort;
        _relaunchItem.Text = Strings.AlwaysRunWithDebugPort;
        _relaunchItem.ToolTipText = Strings.AlwaysRunWithDebugPortTip;
        _sessionPriorityItem.Text = Strings.SessionPriority;
        _sessionPriorityItem.ToolTipText = Strings.SessionPriorityTip;
        _removeNotificationsItem.Text = Strings.RemoveTrackChangeNotifications;
        _removeNotificationsItem.ToolTipText = Strings.RemoveTrackChangeNotificationsTip;
        _suppressBannerItem.Text = Strings.SuppressNotificationBanner;
        _suppressBannerItem.ToolTipText = Strings.SuppressNotificationBannerTip;
        _saveArtworkItem.Text = Strings.SaveArtworkOffline;
        _saveArtworkItem.ToolTipText = Strings.SaveArtworkOfflineTip;
        _languageMenu.Text = Strings.LanguageMenu;
        _exitItem.Text = Strings.Exit;

        foreach (var item in _sourceItems)
        {
            switch ((MetadataSource)item.Tag!)
            {
                case MetadataSource.Auto:
                    item.Text = Strings.SourceAuto;
                    item.ToolTipText = Strings.SourceAutoTip;
                    break;

                case MetadataSource.Cdp:
                    item.Text = Strings.SourceCdp;
                    item.ToolTipText = Strings.SourceCdpTip;
                    break;

                case MetadataSource.Notification:
                    item.Text = Strings.SourceNotification;
                    item.ToolTipText = Strings.SourceNotificationTip;
                    break;
            }
        }
    }

    private static void ApplyDropDownTheme(ToolStripDropDown dropDown, ToolStripRenderer renderer)
    {
        dropDown.Renderer = renderer;
        dropDown.BackColor = Theme.Surface;
        dropDown.ForeColor = Theme.Text;
        dropDown.Font = Theme.BodyFont;
        dropDown.Padding = new Padding(4, 6, 4, 6);
        dropDown.DropShadowEnabled = true;

        if (dropDown is ToolStripDropDownMenu dropDownMenu)
        {
            dropDownMenu.ShowImageMargin = false;
            dropDownMenu.ShowCheckMargin = true;
        }
    }

    private ToolStripMenuItem Toggle(string text, string tooltip, bool initial, Action<bool> onChanged)
    {
        var item = new ToolStripMenuItem(text)
        {
            CheckOnClick = true,
            Checked = initial,
            ToolTipText = tooltip,
        };

        item.CheckedChanged += (_, _) =>
        {
            onChanged(item.Checked);
            _settings.Save();
        };

        return item;
    }

    /// <summary>
    /// Initialization is driven from handle creation, not Load. Load only fires
    /// when a form is actually shown, and this one deliberately never is.
    /// </summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Every handle, not only the first: a recreated window would otherwise come
        // back with the light system title bar.
        WindowTheme.Apply(Handle);

        if (_initialized)
            return;

        _initialized = true;
        BeginInvoke(new Func<Task>(InitializeAsync));

        // With CDP the position is read back from the player; without it, it is
        // estimated locally. Either way it has to be pushed on a cadence.
        _timelineTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        _timelineTimer.Tick += (_, _) => _ = OnTimelineTickAsync();
        _timelineTimer.Start();

        _monitorTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _monitorTimer.Tick += (_, _) => _ = OnMonitorTickAsync();
        _monitorTimer.Start();
    }

    protected override void SetVisibleCore(bool value)
    {
        // Start hidden, but still force handle creation so SMTC has an HWND.
        if (!IsHandleCreated)
        {
            CreateHandle();
            value = false;
        }

        base.SetVisibleCore(value);
    }

    /// <summary>
    /// Loads the shipped icon, degrading to the stock one rather than failing to
    /// start if it is missing or unreadable.
    /// </summary>
    private static Icon LoadAppIcon()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");

        try
        {
            if (File.Exists(path))
                return new Icon(path);

            Log.Write($"app icon not found at {path}; using the system default");
        }
        catch (Exception ex)
        {
            Log.Write($"app icon could not be loaded ({ex.Message}); using the system default");
        }

        return SystemIcons.Application;
    }

    private void ShowLog()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private async Task InitializeAsync()
    {
        try
        {
            _artwork = new ArtworkProvider(Write) { KeepCache = _settings.KeepArtworkCache };

            _publisher = new SmtcPublisher(Handle, _artwork, Write);
            _publisher.ButtonPressed += OnButtonPressed;
            Write("SMTC session created");

            // Armed before any metadata source starts. The notification listener
            // replays the newest toast from the Action Center on start-up, and that
            // toast can belong to an Amazon Music run that has already ended.
            _processes.RunningChanged += OnAmazonRunningChanged;
            _processes.Poll();

            _amazon = new AmazonSessionWatcher(Write);
            _amazon.PlaybackStatusChanged += OnAmazonPlaybackStatusChanged;
            _amazon.CurrentSessionChanged += OnCurrentSessionChanged;
            await _amazon.StartAsync();

            _cdp = new CdpWatcher(Write);
            _cdp.TrackDetected += track => BeginInvoke(() => PublishTrack(track, fromCdp: true));
            _cdp.PositionUpdated += (position, duration) =>
                BeginInvoke(() => _publisher?.ReportPosition(position, duration));

            if (_settings.RemoteDebuggingPort <= 0)
            {
                _settings.RemoteDebuggingPort = AmazonLauncher.PickFreePort();
                _settings.Save();
            }

            _monitor = new AmazonMusicMonitor(Write) { Port = _settings.RemoteDebuggingPort };
            _monitor.Relaunching += window => _processes.SuppressExitFor(window);

            Write($"metadata source: {_settings.MetadataSource}, debug port {_settings.RemoteDebuggingPort}");
            ApplySourceSetting();

            if (UsesCdp)
                await ConnectCdpAsync();
        }
        catch (Exception ex)
        {
            Write($"!! startup failed: {ex}");
        }
    }

    /// <summary>
    /// Brings the watchers in line with the current settings. Safe to call at any
    /// time - the source can be switched from the tray while the bridge is running.
    /// </summary>
    private void ApplySourceSetting()
    {
        _monitor.Enabled = UsesCdp && _settings.AutoRelaunchAmazonMusic;
        _monitor.Reset();

        if (!UsesCdp)
            _cdp?.Disconnect();

        if (UsesNotifications)
            _ = StartNotificationsAsync();

        // Covers Cdp-only mode, where StartNotificationsAsync never runs and so
        // never gets a chance to (re)apply this. Under Auto/Notification this is an
        // early pass against whatever _notificationsAllowed currently holds;
        // StartNotificationsAsync corrects it once real access is known.
        ApplyBannerSuppression();
    }

    /// <summary>
    /// Brings Windows' per-app banner setting in line with the notification
    /// toggles. Suppressing needs all three: both toggles on, and - whenever
    /// notifications are actually in use - permission actually granted. Without
    /// that last check, a denied prompt would leave banners off with nothing left
    /// to ever clear the Action Center, which is worse than either setting alone.
    /// </summary>
    private void ApplyBannerSuppression()
    {
        var canSuppress = _settings is { RemoveNotificationsAfterProcessing: true, SuppressNotificationBanner: true }
            && (!UsesNotifications || _notificationsAllowed);

        if (canSuppress)
            NotificationBannerSuppressor.Apply(_settings, Write);
        else
            NotificationBannerSuppressor.Restore(_settings, Write);

        // Apply/Restore record what they replaced, and that has to outlive the run
        // that made the change or the user's own setting cannot be put back.
        _settings.Save();
    }

    /// <summary>
    /// Starts the notification listener once. Never called under
    /// <see cref="MetadataSource.Cdp"/>, which is the point of that mode: the
    /// listener can read every app's toasts, so its permission is not requested
    /// unless the bridge might actually use it.
    /// </summary>
    private async Task StartNotificationsAsync()
    {
        if (_notifications is not null)
            return;

        try
        {
            _notifications = new NotificationWatcher(Write, () => _amazon.GetArtistNow())
            {
                RemoveAfterProcessing = _settings.RemoveNotificationsAfterProcessing,
            };
            _notifications.TrackDetected += track => BeginInvoke(() => PublishTrack(track, fromCdp: false));

            _notificationsAllowed = await _notifications.StartAsync();

            // Re-evaluated now that access is actually known - the pass in
            // ApplySourceSetting ran before this await and could not have known it.
            ApplyBannerSuppression();
        }
        catch (Exception ex)
        {
            Write($"!! notification listener failed to start: {ex.Message}");
        }
    }

    private async Task OnTimelineTickAsync()
    {
        if (_polling)
            return;

        _polling = true;
        try
        {
            if (_cdp is { IsConnected: true } cdp)
                await cdp.PollAsync();
            else
                _publisher?.PublishTimeline();
        }
        catch (Exception ex)
        {
            Write($"timeline tick failed: {ex.Message}");
        }
        finally
        {
            _polling = false;
        }
    }

    private async Task OnMonitorTickAsync()
    {
        try
        {
            // The process gate applies in every metadata source mode, so it runs
            // ahead of the CDP-only work below. This only detects Amazon Music
            // starting; an exit arrives from Process.Exited within a moment.
            _processes.Poll();

            // Independent of the metadata source: Windows can hand the current
            // session to Amazon Music in either mode.
            _ = ReassertCurrentSessionIfNeededAsync();

            if (!UsesCdp || _cdp is null)
                return;

            _monitor.Tick(_cdp.IsConnected);

            if (!_cdp.IsConnected)
                await ConnectCdpAsync();
        }
        catch (Exception ex)
        {
            Write($"monitor tick failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Marshals a watcher callback onto the UI thread, dropping it if the form has
    /// gone away underneath it.
    /// </summary>
    private void PostToUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        try
        {
            BeginInvoke(action);
        }
        catch (ObjectDisposedException)
        {
            // Shutting down.
        }
        catch (InvalidOperationException)
        {
            // The handle went away between the check and the call.
        }
    }

    private void OnAmazonRunningChanged(bool running)
    {
        if (running)
            return;

        // Whatever the session is showing belongs to a process that no longer
        // exists. The CDP socket died with it, so drop that too rather than waiting
        // for the next poll to notice.
        _cdp?.Disconnect();
        ClearSession("Amazon Music is not running");
    }

    /// <summary>
    /// The one way the bridge's SMTC session comes down. Idempotent, and silent when
    /// it is already down.
    /// </summary>
    private void ClearSession(string reason)
    {
        // Dropped either way, so that whatever comes back is republished in full and
        // the position clock is re-anchored rather than resumed mid-track.
        _currentTrack = null;

        // Amazon Music's own session goes away during a relaunch as surely as it
        // does when the user quits, and this path is reached for both. Holding here
        // is what keeps media widgets from blinking through a restart the bridge
        // asked for itself.
        if (_processes.IsRelaunching)
            return;

        if (_publisher is not { IsEnabled: true })
            return;

        _publisher.Clear();
        Write($"SMTC session cleared ({reason})");
    }

    /// <summary>
    /// Tries the configured port, then whatever Chromium last wrote to
    /// DevToolsActivePort - which is how an ephemeral port is discovered.
    /// </summary>
    private async Task ConnectCdpAsync()
    {
        if (_cdp is null || _cdp.IsConnected || _connecting)
            return;

        _connecting = true;
        try
        {
            var ports = new List<int>();
            if (_settings.RemoteDebuggingPort > 0)
                ports.Add(_settings.RemoteDebuggingPort);

            if (AmazonPaths.FindDevToolsPort() is { } discovered && !ports.Contains(discovered))
                ports.Add(discovered);

            foreach (var port in ports)
            {
                if (await _cdp.TryConnectAsync(port))
                    return;
            }
        }
        finally
        {
            _connecting = false;
        }
    }

    private void RestartAmazonMusic()
    {
        _monitor.Reset();
        _cdp?.Disconnect();

        // Opened here, on the UI thread, before the kill is dispatched: this is the
        // bridge's own doing, not the user quitting Amazon Music.
        _processes.SuppressExitFor(ManualRelaunchGrace);

        Task.Run(() => AmazonLauncher.Relaunch(_settings.RemoteDebuggingPort, Write));
    }

    /// <summary>
    /// Publishes a detected track. CDP wins whenever it is connected: it is the
    /// only source that keeps working while Amazon Music has focus, and unlike the
    /// toast it carries the real album rather than the playback context.
    /// </summary>
    private void PublishTrack(TrackInfo track, bool fromCdp)
    {
        if (_publisher is null)
            return;

        // A CDP poll still in flight, or a toast replayed out of the Action Center,
        // must not stand the session back up after Amazon Music has gone. Silent on
        // purpose: in notification mode a stale toast can arrive repeatedly.
        if (!_processes.IsRunning)
            return;

        if (!fromCdp && _cdp is { IsConnected: true })
            return;

        if (track.SameTrackAs(_currentTrack))
            return;

        _currentTrack = track;

        _ = PublishTrackAsync(track);
    }

    private async Task PublishTrackAsync(TrackInfo track)
    {
        if (_publisher is null)
            return;

        _publishing = true;
        await _publishGate.WaitAsync();
        try
        {
            await _publisher.UpdateAsync(track);

            // UpdateAsync fetches artwork, so it can take seconds, and its last act
            // is IsEnabled = true. If Amazon Music died in that window the session
            // has just come back up behind an earlier Clear().
            if (!_processes.IsRunning)
            {
                ClearSession("Amazon Music exited while the track was being published");
                return;
            }

            ApplyPlaybackStatus(_amazon.GetPlaybackStatus());

            // CDP reports the exact length; the notification path has to go looking.
            var duration = track.Duration ?? DurationLookup.Find(track);
            _publisher.BeginTrack(duration);

            Write(duration is null
                ? "duration unknown (not in Amazon's catalog cache)"
                : $"duration: {duration:mm\\:ss}");
        }
        catch (Exception ex)
        {
            Write($"!! publish failed: {ex.Message}");
        }
        finally
        {
            _publishGate.Release();
            _publishing = false;
        }

        // A track change is when Amazon Music most often grabs the current-session
        // slot. Check right after publishing instead of waiting for the next tick.
        _ = ReassertCurrentSessionIfNeededAsync();
    }

    private void OnAmazonPlaybackStatusChanged(GlobalSystemMediaTransportControlsSessionPlaybackStatus? status) =>
        BeginInvoke(() => ApplyPlaybackStatus(status));

    private void OnCurrentSessionChanged() =>
        PostToUi(() => _ = ReassertCurrentSessionIfNeededAsync());

    /// <summary>
    /// Windows has no setter for the current SMTC session, so the only lever is to
    /// register ours again. Do that only when Amazon Music actually holds the slot,
    /// otherwise this would steal focus from unrelated players.
    /// </summary>
    private async Task ReassertCurrentSessionIfNeededAsync()
    {
        if (!_settings.SessionPriority || _exiting || _reasserting || _publishing ||
            _publisher is not { IsEnabled: true } publisher)
            return;

        if (_currentTrack is not { } track || !_processes.IsRunning || _processes.IsRelaunching)
            return;

        if (DateTime.UtcNow - _lastSessionReassertUtc < SessionReassertCooldown)
            return;

        if (!_amazon.IsAmazonMusicCurrent())
            return;

        _reasserting = true;
        _lastSessionReassertUtc = DateTime.UtcNow;
        await _publishGate.WaitAsync();

        try
        {
            Write("Amazon Music owns the current SMTC session; re-registering the bridge session");
            await publisher.ReassertAsync(track);

            if (!_processes.IsRunning)
            {
                ClearSession("Amazon Music exited while the SMTC session was being re-registered");
                return;
            }

            ApplyPlaybackStatus(_amazon.GetPlaybackStatus());

            if (!_amazon.IsPresent)
                return;

            var duration = track.Duration ?? DurationLookup.Find(track);
            publisher.BeginTrack(duration);
            Write("bridge SMTC session re-registered");
        }
        catch (Exception ex)
        {
            Write($"!! session re-register failed: {ex.Message}");
        }
        finally
        {
            _publishGate.Release();
            _reasserting = false;
        }
    }

    private void ApplyPlaybackStatus(GlobalSystemMediaTransportControlsSessionPlaybackStatus? status)
    {
        if (_publisher is null)
            return;

        if (status is null || !_amazon.IsPresent || !_processes.IsRunning)
        {
            ClearSession("Amazon Music has no media session");
            return;
        }

        _publisher.PlaybackStatus = status switch
        {
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing => MediaPlaybackStatus.Playing,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused => MediaPlaybackStatus.Paused,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped => MediaPlaybackStatus.Stopped,
            GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed => MediaPlaybackStatus.Closed,
            // Changing and Opening are both transient while a track loads. Holding
            // the current status keeps anything mirroring this session from
            // blinking on every skip.
            _ => _publisher.PlaybackStatus,
        };
    }

    private void OnButtonPressed(SystemMediaTransportControlsButton button)
    {
        // Our session is a facade; the real transport lives in Amazon Music.
        _ = button switch
        {
            SystemMediaTransportControlsButton.Play => _amazon.TryPlayAsync(),
            SystemMediaTransportControlsButton.Pause => _amazon.TryPauseAsync(),
            SystemMediaTransportControlsButton.Next => _amazon.TrySkipNextAsync(),
            SystemMediaTransportControlsButton.Previous => _amazon.TrySkipPreviousAsync(),
            _ => Task.FromResult(false),
        };
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        // This form is the Application.Run main form, so closing it would end the
        // process. Closing the log means "put it away", not "stop bridging" -
        // only the tray's Exit item really quits.
        //
        // The check is a denylist rather than `== UserClosing`: the X button
        // arrives as WM_SYSCOMMAND/SC_CLOSE, but Alt+F4 and a bare WM_CLOSE come
        // through with CloseReason.None and would otherwise still kill the app.
        // Windows shutdown and Task Manager must always be allowed through.
        var forced = e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing;

        if (!_exiting && !forced)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        _tray.Visible = false;
        _timelineTimer?.Stop();
        _monitorTimer?.Stop();
        // First, so no late exit callback can reach a disposed publisher.
        _processes.Dispose();
        _cdp?.Dispose();
        _publisher?.Dispose();
    }

    private void ExitApplication()
    {
        _exiting = true;
        Close();
    }

    private static void Write(string message) => Log.Write(message);

    private void AppendToView(string line)
    {
        if (IsDisposed || !IsHandleCreated)
            return;

        try
        {
            if (_log.InvokeRequired)
                _log.BeginInvoke(() => _log.AppendText(line + Environment.NewLine));
            else
                _log.AppendText(line + Environment.NewLine);
        }
        catch (ObjectDisposedException)
        {
            // Shutting down.
        }
    }
}
