using System;
using NotchPeninsula.Plugins;
using SkiaSharp;

namespace NPS.HecateBattery;

internal sealed class InphicDetailPage : IDetailPage
{
    private const float DesignW = 340f;
    private const float DesignH = 212f;
    private static readonly (WidgetStyle Style, string Action, string Label, SKRect Rect)[] StyleOptions =
    {
        (WidgetStyle.Classic, "style.classic", "经典描边", new(18f, 134f, 114f, 155f)),
        (WidgetStyle.Capsule, "style.capsule", "彩色胶囊", new(122f, 134f, 218f, 155f)),
        (WidgetStyle.Minimal, "style.minimal", "极简细框", new(226f, 134f, 322f, 155f)),
        (WidgetStyle.Liquid, "style.liquid", "液位鼠标", new(18f, 161f, 114f, 182f)),
        (WidgetStyle.Ring, "style.ring", "环形电量", new(122f, 161f, 218f, 182f)),
        (WidgetStyle.Segments, "style.segments", "分段数显", new(226f, 161f, 322f, 182f)),
    };

    private readonly HecateBatteryPlugin _plugin;

    public InphicDetailPage(HecateBatteryPlugin plugin)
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

        BatterySnapshot snapshot = _plugin.InphicSnapshot;
        SKColor primary = frame.Theme.TextColor.WithAlpha(frame.Alpha);
        SKColor secondary = frame.Theme.SubTextColor.WithAlpha(frame.Alpha);
        bool connected = snapshot.State == LinkState.Ok;
        int level = connected ? snapshot.Level : -1;

        BatteryPower power = snapshot.Reading.Power;
        bool onExternalPower = power is BatteryPower.Charging or BatteryPower.Full;
        SKColor chargingColor = HecateBatteryPlugin.ChargingColor.WithAlpha(frame.Alpha);
        SKColor levelColor = !connected ? secondary : onExternalPower ? chargingColor :
            level <= 20 ? HecateBatteryPlugin.WarningColor.WithAlpha(frame.Alpha) : primary;
        string connection = snapshot.Connection switch
        {
            BatteryConnection.InphicUsb => "USB 直连",
            BatteryConnection.InphicReceiver => "8K 无线接收器",
            _ => "未连接",
        };
        string status = power switch
        {
            BatteryPower.Charging => "充电中 · 电量可能暂不更新",
            BatteryPower.Full => "已充满",
            BatteryPower.Discharging => "未充电",
            _ => "等待电量上报",
        };
        BatteryWidgetRenderer.DrawMouse(canvas, 24f, 21f, primary);
        DrawText(canvas, "INPHIC IN9 PRO V2", 37f, 26f, 15f, true, primary);
        DrawText(canvas, connection, 18f, 43f, 10.5f, false, secondary);
        DrawText(canvas, connected ? level + "%" : "--", 18f, 81f, 32f, true, levelColor);
        DrawText(canvas, status, 118f, 78f, 11f, false, onExternalPower ? chargingColor : secondary);

        using (var track = new SKPaint
        {
            IsAntialias = true,
            Color = frame.Theme.SubTextColor.WithAlpha((byte)(frame.Alpha * 0.25f)),
        })
        using (var bar = new SKPaint
        {
            IsAntialias = true,
            Color = levelColor,
        })
        {
            canvas.DrawRoundRect(new SKRect(18f, 92f, 322f, 100f), 4f, 4f, track);
            if (connected && level > 0)
                canvas.DrawRoundRect(new SKRect(18f, 92f, 18f + 304f * level / 100f, 100f),
                    4f, 4f, bar);
        }

        DrawText(canvas, "组件样式", 18f, 123f, 10.5f, false, secondary);
        foreach (var option in StyleOptions)
            HecateDetailPage.DrawStyleButton(canvas, option.Rect, option.Label,
                _plugin.Style == option.Style, primary, secondary, frame.Alpha);

        string updated = snapshot.UpdatedUtcTicks > 0
            ? new DateTime(snapshot.UpdatedUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss")
            : "—";
        DrawText(canvas, "上次更新 " + updated, 18f, 202f, 10.5f, false, secondary);
        canvas.Restore();
    }

    public WidgetHit HitTest(float x, float y, SKRect rect)
    {
        float scale = ScaleFor(rect);
        if (scale <= 0) return WidgetHit.None;
        float sx = (x - rect.Width / 2f) / scale + DesignW / 2f;
        float sy = (y - rect.Height / 2f) / scale + DesignH / 2f;
        foreach (var option in StyleOptions)
            if (option.Rect.Contains(sx, sy)) return new WidgetHit(option.Action);
        return WidgetHit.None;
    }

    public void OnAction(string? action, float x, float y)
    {
        foreach (var option in StyleOptions)
        {
            if (option.Action != action) continue;
            _plugin.SetWidgetStyle(option.Style);
            return;
        }
    }

    private static float ScaleFor(SKRect rect) => Math.Min(1f, Math.Min(rect.Width / DesignW, rect.Height / DesignH));

    private static void DrawText(SKCanvas canvas, string value, float x, float y,
        float size, bool semiBold, SKColor color)
    {
        using var paint = new SKPaint
        {
            IsAntialias = true,
            TextSize = size,
            Color = color,
        };
        SKTypeface? face = semiBold ? PluginFont.SemiBold() : PluginFont.Normal();
        if (face != null) paint.Typeface = face;
        canvas.DrawText(value, x, y, paint);
    }
}
