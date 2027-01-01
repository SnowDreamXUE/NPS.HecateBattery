// BatterySnapshot.cs
// 不可变电量快照与链路状态。后台轮询线程写入、渲染线程读取，
// 通过 Volatile.Read/Write 交接，绘制层不做加锁。
namespace NPS.HecateBattery;

internal enum LinkState
{
    Reading,
    Ok,

    /// <summary>收到合法状态帧且 byte[5]==0x00：耳机已关机/超出 2.4G 范围。组件自动隐藏。</summary>
    Offline,

    /// <summary>没有检测到目标设备。组件显示 --。</summary>
    Disconnected,
    Error,
}

internal enum BatteryConnection
{
    None,
    Wireless,
    Usb,
    InphicReceiver,
    InphicUsb,
}

internal enum BatteryPower
{
    Unknown,
    Discharging,
    Charging,
    Full,
}

internal readonly record struct BatteryReading(
    int Level, LinkState State, BatteryConnection Connection = BatteryConnection.None,
    BatteryPower Power = BatteryPower.Unknown);

internal sealed record BatterySnapshot(BatteryReading Reading, long UpdatedUtcTicks)
{
    public int Level => Reading.Level;
    public LinkState State => Reading.State;
    public BatteryConnection Connection => Reading.Connection;
}
