using NotchPeninsula.Plugins;
using SkiaSharp;

namespace NPS.HecateBattery;

internal sealed class InphicWidget : IAutoWidthWidget
{
    private readonly HecateBatteryPlugin _plugin;
    private readonly InphicDetailPage _detail;

    public InphicWidget(HecateBatteryPlugin plugin)
    {
        _plugin = plugin;
        _detail = new InphicDetailPage(plugin);
    }

    public string Id => "com.snow.hecatebattery.inphic";
    public string DisplayName => "INPHIC 鼠标电量";
    public IDetailPage? DetailPage => _detail;

    public Box? Layout(float availableHeight) =>
        _plugin.InphicSnapshot.State == LinkState.Ok
            ? BatteryWidgetRenderer.Layout(_plugin.Style, reserveChargeMark: true)
            : null;

    public void Draw(SKCanvas canvas, SKRect rect, WidgetFrame frame)
    {
        BatterySnapshot snapshot = _plugin.InphicSnapshot;
        if (frame.Alpha == 0 || snapshot.State != LinkState.Ok) return;

        BatteryWidgetRenderer.Draw(canvas, rect, frame, snapshot, _plugin.Style,
            snapshot.Reading.Power, mouse: true);
    }

    public WidgetHit HitTest(float x, float y, SKRect rect) => WidgetHit.None;

    public void OnLeftClick(string? action, float x, float y) { }
    public void OnRightClick() { }
    public void OnActivate(IPluginHost host) { }
    public void OnDeactivate() { }
}
