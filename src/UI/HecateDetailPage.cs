// HecateDetailPage.cs
// 右键展开的详情页（固定设计坐标，绘制时按 rect 等比缩放，
// 宿主展开动画期间 rect 是插值尺寸，不能拿它当排版基准）。
// 内容：标题/副标题、大号电量、状态文案、进度条、组件样式切换、上次更新时间与刷新按钮。
using System;
using NotchPeninsula.Plugins;
using SkiaSharp;

namespace NPS.HecateBattery;

internal sealed class HecateDetailPage : IDetailPage
{
    private const float DesignW = 340f;
    private const float DesignH = 299f;
    private static readonly SKRect RefreshButton = new(258f, 16f, 326f, 42f);
    private static readonly SKRect PollNormalButton = new(106f, 108f, 208f, 130f);
    private static readonly SKRect PollEnhancedButton = new(216f, 108f, 322f, 130f);
    private static readonly SKRect UsbChargingButton = new(161f, 254f, 322f, 274f);
    private static readonly (WidgetStyle Style, string Action, string Label, SKRect Rect)[] StyleOptions =
    {
        (WidgetStyle.Classic, "style.classic", "经典描边", new(18f, 188f, 114f, 209f)),
        (WidgetStyle.Capsule, "style.capsule", "彩色胶囊", new(122f, 188f, 218f, 209f)),
        (WidgetStyle.Minimal, "style.minimal", "极简细框", new(226f, 188f, 322f, 209f)),
        (WidgetStyle.Liquid, "style.liquid", "液位耳机", new(18f, 215f, 114f, 236f)),
        (WidgetStyle.Ring, "style.ring", "环形电量", new(122f, 215f, 218f, 236f)),
        (WidgetStyle.Segments, "style.segments", "分段数显", new(226f, 215f, 322f, 236f)),
    };

    private readonly HecateBatteryPlugin _plugin;

    public HecateDetailPage(HecateBatteryPlugin plugin)
    {
        _plugin = plugin;
    }

    public float MeasureWidth() => DesignW;
    public float MeasureHeight() => DesignH;

    public void Draw(SKCanvas canvas, SKRect rect, WidgetFrame frame)
    {
        if (frame.Alpha == 0 || rect.Width <= 0 || rect.Height <= 0) return;

        float scale = ScaleFor(rect);
        if (scale <= 0) return;

        canvas.Save();
        canvas.Translate(rect.MidX, rect.MidY);
        canvas.Scale(scale);
        canvas.Translate(-DesignW / 2f, -DesignH / 2f);

        BatterySnapshot s = _plugin.Snapshot;
        RenderTheme theme = frame.Theme;
        byte alpha = frame.Alpha;

        SKColor mainColor = theme.TextColor.WithAlpha(alpha);
        SKColor subColor = theme.SubTextColor.WithAlpha(alpha);

        DrawText(canvas, "HECATE G3 MAX", 18f, 26f, 15f, true, mainColor);
        string connection = s.Connection switch
        {
            BatteryConnection.Usb => "USB 有线",
            BatteryConnection.Wireless => "2.4G 无线接收器",
            _ => "2.4G 无线 / USB 有线",
        };
        DrawText(canvas, connection, 18f, 43f, 10.5f, false, subColor);

        string big = s.State == LinkState.Ok ? s.Level + "%" : "--";
        SKColor bigColor = s.State == LinkState.Ok
            ? (s.Level <= 20 ? HecateBatteryPlugin.WarningColor : theme.TextColor).WithAlpha(alpha)
            : subColor;
        DrawText(canvas, big, 18f, 81f, 32f, true, bigColor);

        BatteryPower power = _plugin.DisplayPower(s.Reading);
        string status = s.State switch
        {
            LinkState.Reading => "正在读取…",
            LinkState.Ok when s.Connection == BatteryConnection.Usb => power switch
            {
                BatteryPower.Charging => "充电中（试验）",
                BatteryPower.Full => "已充满（试验）",
                BatteryPower.Discharging => "未充电（试验）",
                _ => "充电状态未知",
            },
            LinkState.Ok when power == BatteryPower.Charging => "充电中",
            LinkState.Ok => "耳机已连接",
            LinkState.Offline => "耳机已关机或超出范围",
            LinkState.Disconnected => "请连接 USB 线或 2.4G 接收器",
            _ => "设备无响应",
        };
        bool chargingOrFull = power is BatteryPower.Charging or BatteryPower.Full;
        SKColor statusColor = chargingOrFull
            ? HecateBatteryPlugin.ChargingColor.WithAlpha(alpha)
            : subColor;
        DrawText(canvas, status, 118f, 78f, 11f, false, statusColor);

        float progress = s.State == LinkState.Ok
            ? Math.Clamp(s.Level / 100f, 0f, 1f)
            : 0f;

        using (var track = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = theme.SubTextColor.WithAlpha((byte)(alpha * 0.25f)),
        })
        using (var bar = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = chargingOrFull ? statusColor : bigColor,
        })
        {
            canvas.DrawRoundRect(new SKRect(18f, 92f, 322f, 100f), 4f, 4f, track);
            if (progress > 0.01f)
            {
                float w = 304f * progress;
                canvas.DrawRoundRect(new SKRect(18f, 92f, 18f + w, 100f), 4f, 4f, bar);
            }
        }

        DrawText(canvas, "查询模式", 18f, 122f, 10.5f, false, subColor);
        DrawStyleButton(canvas, PollNormalButton, "普通 30 秒",
            _plugin.PollMode == PollingMode.Normal, mainColor, subColor, alpha);
        DrawStyleButton(canvas, PollEnhancedButton, "增强 5 秒",
            _plugin.PollMode == PollingMode.Enhanced, mainColor, subColor, alpha);
        DrawText(canvas, "增强模式查询更频繁，可能触发异常连接播报。",
            18f, 148f, 10f, false, subColor);
        DrawText(canvas, "关联原因尚未证实。",
            18f, 161f, 10f, false, subColor);

        DrawText(canvas, "组件样式", 18f, 180f, 10.5f, false, subColor);
        foreach (var option in StyleOptions)
            DrawStyleButton(canvas, option.Rect, option.Label, _plugin.Style == option.Style,
                mainColor, subColor, alpha);

        DrawText(canvas, "USB 充电状态（待验证）", 18f, 267f, 10.5f, false, subColor);
        DrawStyleButton(canvas, UsbChargingButton, _plugin.ExperimentalUsbCharging ? "关闭试验识别" : "试用充电识别",
            _plugin.ExperimentalUsbCharging, mainColor, subColor, alpha);

        string when = "—";
        if (s.UpdatedUtcTicks > 0)
        {
            when = new DateTime(s.UpdatedUtcTicks, DateTimeKind.Utc)
                .ToLocalTime()
                .ToString("HH:mm:ss");
        }
        DrawText(canvas,
            "上次更新 " + when + " · 左键点击岛上的组件可立即刷新",
            18f, 289f, 10.5f, false, subColor);

        using (var border = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            Color = subColor,
        })
        {
            canvas.DrawRoundRect(RefreshButton, 7f, 7f, border);
        }

        using (var measure = new SKPaint { IsAntialias = true, TextSize = 11f })
        {
            SKTypeface? face = PluginFont.SemiBold();
            if (face != null) measure.Typeface = face;
            float w = measure.MeasureText("刷新");
            DrawText(canvas, "刷新",
                RefreshButton.MidX - w / 2f,
                RefreshButton.MidY + 4f,
                11f, true, mainColor);
        }

        canvas.Restore();
    }

    public WidgetHit HitTest(float x, float y, SKRect rect)
    {
        float scale = ScaleFor(rect);
        if (scale <= 0) return WidgetHit.None;
        float sx = (x - rect.Width / 2f) / scale + DesignW / 2f;
        float sy = (y - rect.Height / 2f) / scale + DesignH / 2f;
        if (RefreshButton.Contains(sx, sy)) return new WidgetHit("refresh");
        if (PollNormalButton.Contains(sx, sy)) return new WidgetHit("poll.normal");
        if (PollEnhancedButton.Contains(sx, sy)) return new WidgetHit("poll.enhanced");
        if (UsbChargingButton.Contains(sx, sy)) return new WidgetHit("usb.charging");
        foreach (var option in StyleOptions)
            if (option.Rect.Contains(sx, sy)) return new WidgetHit(option.Action);
        return WidgetHit.None;
    }

    private static float ScaleFor(SKRect rect) => Math.Min(1f, Math.Min(rect.Width / DesignW, rect.Height / DesignH));

    public void OnAction(string? action, float x, float y)
    {
        switch (action)
        {
            case "refresh":
                _plugin.RequestRefresh();
                break;
            case "poll.normal":
                _plugin.SetPollingMode(PollingMode.Normal);
                break;
            case "poll.enhanced":
                _plugin.SetPollingMode(PollingMode.Enhanced);
                break;
            case "usb.charging":
                _plugin.ToggleExperimentalUsbCharging();
                break;
            default:
                foreach (var option in StyleOptions)
                {
                    if (option.Action != action) continue;
                    _plugin.SetWidgetStyle(option.Style);
                    break;
                }
                break;
        }
    }

    private static void DrawStyleButton(
        SKCanvas canvas,
        SKRect r,
        string label,
        bool selected,
        SKColor mainColor,
        SKColor subColor,
        byte alpha)
    {
        if (selected)
        {
            using (var fill = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                Color = subColor.WithAlpha((byte)(alpha * 0.18f)),
            })
            {
                canvas.DrawRoundRect(r, 9f, 9f, fill);
            }
        }

        using (var border = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = selected ? 1.2f : 1f,
            Color = selected ? mainColor : subColor.WithAlpha((byte)(alpha * 0.55f)),
        })
        {
            canvas.DrawRoundRect(r, 9f, 9f, border);
        }

        using (var measure = new SKPaint { IsAntialias = true, TextSize = 10.5f })
        {
            SKTypeface? face = PluginFont.SemiBold();
            if (face != null) measure.Typeface = face;
            float w = measure.MeasureText(label);
            DrawText(canvas, label,
                r.MidX - w / 2f, r.MidY + 3.8f, 10.5f, true,
                selected ? mainColor : subColor);
        }
    }

    private static void DrawText(
        SKCanvas canvas,
        string text,
        float x,
        float baseline,
        float size,
        bool semiBold,
        SKColor color)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            TextSize = size,
            Color = color,
        };

        SKTypeface? face = semiBold ? PluginFont.SemiBold() : PluginFont.Normal();
        if (face != null) paint.Typeface = face;

        canvas.DrawText(text, x, baseline, paint);
    }
}
