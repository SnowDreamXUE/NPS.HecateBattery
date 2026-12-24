// HecateBatteryPlugin.cs
// NotchPeninsula 插件入口：注册组件、设备通知、定时查询、低电量提醒与生命周期管理。
// HID 协议细节见 Hardware/HecateHid.cs、Hardware/InphicHid.cs 与协议文档。
using System;
using System.Threading;
using NotchPeninsula;
using NotchPeninsula.Plugins;
using SkiaSharp;

namespace NPS.HecateBattery;

public sealed class HecateBatteryPlugin : INotchPlugin, IDisposable
{
    internal const int NormalPollSeconds = 30;
    internal const int EnhancedPollSeconds = 5;
    internal static readonly SKColor WarningColor = new(0xF0, 0x5A, 0x5A);
    internal static readonly SKColor AccentColor = new(0x56, 0xC8, 0xFF);
    internal static readonly SKColor ChargingColor = new(0x89, 0xDE, 0xB9);

    private readonly HecateHid _hid = new();
    private InphicHid? _inphic;
    private readonly object _refreshLock = new();
    private IPluginHost? _host;
    private IDisposable? _refresh;
    private Timer? _delayedRefresh;
    private HecateDeviceNotifications? _deviceNotifications;
    private HecateWidget? _widget;
    private BatterySnapshot _snapshot = new(new BatteryReading(-1, LinkState.Reading), 0);
    private BatterySnapshot _inphicSnapshot = new(
        new BatteryReading(-1, LinkState.Reading, BatteryConnection.InphicReceiver), 0);
    private bool _polling;
    private bool _refreshPending;
    private bool _manualRefreshPending;
    private bool _hasPolled;
    private long _lastPollStarted;
    private int _refreshGeneration;
    private int _disposed;
    private int _failures;
    private int _lastNotifiedHecate = 101;
    private int _lastNotifiedInphic = 101;
    private int _lastLoggedState = -1;
    private volatile PollingMode _pollingMode = PollingMode.Normal;
    private volatile bool _experimentalUsbCharging;

    public string Id => "com.snow.hecatebattery";
    public string DisplayName => "HECATE / INPHIC 电量";
    public string Version => "1.7.0";
    public string Author => "SnowDream";

    internal BatterySnapshot Snapshot => Volatile.Read(ref _snapshot);
    internal BatterySnapshot InphicSnapshot => Volatile.Read(ref _inphicSnapshot);

    /// <summary>折叠态组件样式（详情页可切换，持久化到 %APPDATA%）。</summary>
    internal WidgetStyle Style { get; private set; } = WidgetStyle.Classic;
    internal PollingMode PollMode => _pollingMode;
    internal int PollSeconds => _pollingMode == PollingMode.Enhanced ? EnhancedPollSeconds : NormalPollSeconds;
    internal bool ExperimentalUsbCharging => _experimentalUsbCharging;

    internal BatteryPower DisplayPower(BatteryReading reading) =>
        reading.Connection == BatteryConnection.Usb && !_experimentalUsbCharging
            ? BatteryPower.Unknown
            : reading.Power;

    public void Initialize(IPluginHost host)
    {
        _host = host;

        Style = SettingsStore.Load();
        _pollingMode = SettingsStore.LoadPollingMode();
        _experimentalUsbCharging = SettingsStore.LoadExperimentalUsbCharging();

        _widget = new HecateWidget(this);
        host.RegisterWidget(_widget);
        host.RegisterWidget(new InphicWidget(this));
        _inphic = new InphicHid(OnInphicReading);

        ConfigureAutomaticRefresh();

        // 不订阅 FontConfig.Changed：宿主 2.1.0 起换字体会自行重测插件宽度，
        // 且本组件 Layout 全部是定宽盒子，与字体无关（绘制字体每帧现取）。

        // HID I/O 投递到后台线程。
        SchedulePoll();
    }

    private void SchedulePoll() => SchedulePoll(false, -1);

    private void SchedulePoll(bool manual, int generation)
    {
        lock (_refreshLock)
        {
            if (Volatile.Read(ref _disposed) != 0 ||
                (generation >= 0 && generation != _refreshGeneration) ||
                (manual && _polling)) return;
            _refreshPending = true;
            _manualRefreshPending |= manual;
            StartPendingPoll();
        }
    }

    private void StartPendingPoll()
    {
        if (!_refreshPending || _polling || Volatile.Read(ref _disposed) != 0) return;

        long elapsed = Environment.TickCount64 - _lastPollStarted;
        long delay = _hasPolled && !_manualRefreshPending
            ? Math.Max(0, PollSeconds * 1000L - elapsed)
            : 0;
        if (delay > 0)
        {
            _delayedRefresh?.Change((int)delay, Timeout.Infinite);
            return;
        }

        _refreshPending = false;
        _manualRefreshPending = false;
        _polling = true;
        _hasPolled = true;
        _lastPollStarted = Environment.TickCount64;
        ThreadPool.QueueUserWorkItem(_ => PollWorker());
    }

    private void PollWorker()
    {
        try { DoPoll(); }
        catch (Exception ex) { HandleFailure(ex); }
        finally
        {
            lock (_refreshLock)
            {
                _polling = false;
                StartPendingPoll();
            }
        }
    }

    private void DoPoll()
    {
        BatteryReading reading = _hid.Poll();
        if (Volatile.Read(ref _disposed) != 0) return;

        HandleReading(reading);
    }

    private void OnInphicReading(BatteryReading reading)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        if (reading.State == LinkState.Ok)
        {
            PublishInphic(reading);
            MaybeNotifyLow(reading.Level, BatteryPower.Unknown, "INPHIC IN9 PRO V2",
                ref _lastNotifiedInphic);
            return;
        }

        PublishInphic(reading);
    }

    private void PublishInphic(BatteryReading reading)
    {
        BatterySnapshot previous = InphicSnapshot;
        var snapshot = new BatterySnapshot(reading, reading.State == LinkState.Ok ? DateTime.UtcNow.Ticks : 0);
        Volatile.Write(ref _inphicSnapshot, snapshot);
        if (previous.Reading != reading) TryInvalidateLayout();
    }

    private void HandleReading(BatteryReading reading)
    {
        if (reading.State == LinkState.Ok)
        {
            _failures = 0;
            Publish(reading);
            LogState(0, "已连接，电量 " + reading.Level + "%");
            MaybeNotifyLow(reading.Level, DisplayPower(reading), "HECATE G3 MAX",
                ref _lastNotifiedHecate);
        }
        else if (reading.State == LinkState.Offline)
        {
            _failures = 0;
            Publish(reading);
            LogState(4, "耳机已关机或超出 2.4G 范围，岛上组件已自动隐藏");
        }
        else
        {
            _failures++;
            // 拔掉 USB 后立即清除 USB 状态，同一接口短暂无响应仍保留原有两次防抖。
            if (_failures >= 2 ||
                (Snapshot.Connection == BatteryConnection.Usb && reading.Connection != BatteryConnection.Usb))
            {
                Publish(reading);
                bool present = reading.State == LinkState.Error;
                LogState(present ? 2 : 1, present ? "设备存在但无响应" : "未检测到耳机或接收器");
            }
        }
    }

    private void Publish(BatteryReading reading)
    {
        BatteryReading previous = Snapshot.Reading;
        Volatile.Write(ref _snapshot, new BatterySnapshot(reading, DateTime.UtcNow.Ticks));
        if (previous != reading) TryInvalidateLayout();
    }

    private void HandleFailure(Exception ex)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        _failures++;
        if (_failures >= 2)
            Publish(new BatteryReading(-1, LinkState.Error));

        if (_lastLoggedState != 3)
        {
            _lastLoggedState = 3;
            try { Logger.Error("[HecateBattery] 读取异常", ex); } catch { }
        }
    }

    private void MaybeNotifyLow(int level, BatteryPower power, string device, ref int lastNotified)
    {
        if (power != BatteryPower.Charging && level <= 20 && level < lastNotified - 4)
        {
            lastNotified = level;
            try
            {
                _host?.PostReminder(new ReminderData
                {
                    Title = device + " 电量低",
                    Body = "剩余 " + level + "%，建议尽快充电。",
                    Duration = TimeSpan.FromSeconds(5),
                });
            }
            catch { }
        }

        if (level > 25) lastNotified = 101;
    }

    internal void RequestRefresh()
    {
        SchedulePoll(true, -1);
    }

    /// <summary>切换折叠态组件样式：持久化并触发宿主重测宽度。</summary>
    internal void SetWidgetStyle(WidgetStyle style)
    {
        if (Style == style) return;

        Style = style;
        SettingsStore.Save(style, _pollingMode, _experimentalUsbCharging);
        TryInvalidateLayout();
        LogState(5, "组件样式已切换为 " + (style switch
        {
            WidgetStyle.Capsule => "彩色胶囊",
            WidgetStyle.Minimal => "极简细框",
            WidgetStyle.Liquid => "液位耳机",
            WidgetStyle.Ring => "环形电量",
            WidgetStyle.Segments => "分段数显",
            _ => "经典描边",
        }));
    }

    internal void ToggleExperimentalUsbCharging()
    {
        _experimentalUsbCharging = !_experimentalUsbCharging;
        SettingsStore.Save(Style, _pollingMode, _experimentalUsbCharging);
        TryInvalidateLayout();
    }

    internal void SetPollingMode(PollingMode mode)
    {
        if (_pollingMode == mode) return;

        ConfigureAutomaticRefresh(mode);
        SettingsStore.Save(Style, mode, _experimentalUsbCharging);
        TryInvalidateLayout();
        LogState(6, "查询模式已切换为 " + (mode == PollingMode.Enhanced ? "增强模式" : "普通模式"));
    }

    private void ConfigureAutomaticRefresh(PollingMode? mode = null)
    {
        int generation;
        Timer? oldTimer;
        IDisposable? oldRefresh;
        HecateDeviceNotifications? oldNotifications;
        lock (_refreshLock)
        {
            if (mode.HasValue) _pollingMode = mode.Value;
            generation = ++_refreshGeneration;
            _refreshPending = false;
            _manualRefreshPending = false;
            oldTimer = _delayedRefresh;
            oldRefresh = _refresh;
            oldNotifications = _deviceNotifications;
            _delayedRefresh = null;
            _refresh = null;
            _deviceNotifications = null;
        }

        oldTimer?.Dispose();
        oldRefresh?.Dispose();
        oldNotifications?.Dispose();

        var timer = new Timer(_ => SchedulePoll(false, generation), null,
            Timeout.Infinite, Timeout.Infinite);
        IDisposable? refresh = _host?.ScheduleRefresh(TimeSpan.FromSeconds(PollSeconds),
            () => SchedulePoll(false, generation));
        HecateDeviceNotifications? notifications = null;
        if (_pollingMode == PollingMode.Enhanced)
        {
            try
            {
                notifications = new HecateDeviceNotifications(
                    () => SchedulePoll(false, generation));
            }
            catch (Exception ex)
            {
                try { Logger.Error("[HecateBattery] 设备通知不可用，继续定时查询", ex); } catch { }
            }
        }

        lock (_refreshLock)
        {
            if (generation == _refreshGeneration && Volatile.Read(ref _disposed) == 0)
            {
                _delayedRefresh = timer;
                _refresh = refresh;
                _deviceNotifications = notifications;
                return;
            }
        }

        timer.Dispose();
        refresh?.Dispose();
        notifications?.Dispose();
    }

    private void TryInvalidateLayout()
    {
        try { _host?.InvalidateWidgetLayout(); } catch { }
    }

    private void LogState(int state, string message)
    {
        if (_lastLoggedState == state) return;
        _lastLoggedState = state;
        try { Logger.Info("[HecateBattery] " + message); } catch { }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        _deviceNotifications?.Dispose();
        _deviceNotifications = null;
        _refresh?.Dispose();
        _refresh = null;
        lock (_refreshLock)
        {
            _refreshGeneration++;
            _delayedRefresh?.Dispose();
            _delayedRefresh = null;
            _refreshPending = false;
        }
        _inphic?.Dispose();
        _inphic = null;
    }
}
