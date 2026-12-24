// HecateWidget.cs
// 折叠态组件：三款传统电池样式，以及液位耳机、环形电量、分段数显。
// 电量 ≤ 20% 或未连接时按既有规则变色/置灰；关机(Offline)整组件隐藏。
// 只读不可变快照并绘制；宽度变化后由插件调用 InvalidateWidgetLayout 触发宿主重测。
// 适配宿主 2.1.0 AutoWidth 协议：实现 IAutoWidthWidget，宽度由宿主按 Layout 盒子测量
//（不再实现老协议 MeasureWidth），槽位两侧 1px 留白由宿主统一加，绘制用 ContentRect 取内容区。
using NotchPeninsula.Plugins;
using SkiaSharp;

namespace NPS.HecateBattery;

internal sealed class HecateWidget : IAutoWidthWidget
{
    private readonly HecateBatteryPlugin _plugin;
    private readonly HecateDetailPage _detail;

    public HecateWidget(HecateBatteryPlugin plugin)
    {
        _plugin = plugin;
        _detail = new HecateDetailPage(plugin);
    }

    public string Id => "com.snow.hecatebattery.widget";
    public string DisplayName => "HECATE 耳机电量";
    public IDetailPage? DetailPage => _detail;

    // 宽度只有「恒定 / 0（隐藏）」两态，不随内容抖动：保持默认 false，
    // 宿主对固定宽组件零额外开销，显示/隐藏切换即时生效（没有 600ms 收窄迟滞）。
    public Box? Layout(float availableHeight)
    {
        // 耳机已关机/超出范围：返回 null（0 宽），宿主本帧不分配空间、不绘制、不注册命中区（自动隐藏）。
        // 开机重连后轮询刷新快照并触发 InvalidateWidgetLayout，组件自动恢复显示。
        if (_plugin.Snapshot.State == LinkState.Offline) return null;

        // 各样式沿用固定宽度，并预留闪电位置。
        return BatteryWidgetRenderer.Layout(_plugin.Style, reserveChargeMark: true);
    }

    public void Draw(SKCanvas canvas, SKRect rect, WidgetFrame frame)
    {
        if (frame.Alpha == 0) return;

        BatterySnapshot s = _plugin.Snapshot;
        if (s.State == LinkState.Offline) return; // 宿主宽度缓存刷新前的过渡帧，不画

        BatteryWidgetRenderer.Draw(canvas, rect, frame, s, _plugin.Style,
            _plugin.DisplayPower(s.Reading), mouse: false);
    }

    public WidgetHit HitTest(float x, float y, SKRect rect)
    {
        return x >= 0 && x <= rect.Width && y >= 0 && y <= rect.Height
            ? new WidgetHit("refresh")
            : WidgetHit.None;
    }

    public void OnLeftClick(string? action, float x, float y)
    {
        if (action == "refresh") _plugin.RequestRefresh();
    }

    public void OnRightClick() { }

    public void OnActivate(IPluginHost host) { }

    public void OnDeactivate() { }
}
