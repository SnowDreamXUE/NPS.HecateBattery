# INPHIC IN9 PRO V2 电量报告

本文记录本机对 INPHIC IN9 PRO V2 与 8K 接收器的实测。协议解析基于 `1D57:FA65` 的 `MI_02&COL03` HID 接口。

## 设备接口

| 项目 | 实测值 |
|---|---|
| USB VID:PID | `1D57:FA65` |
| HID 接口 | `MI_02&COL03` |
| Usage Page / Usage | `FF00 / 0001` |
| Input Report 长度 | 5 字节 |
| 上报间隔 | 约 2 秒 |
| 传输方式 | 接收器主动上报，插件只读监听 |

## 实测报告

驱动打开时，驱动界面显示 89%，连续 30 秒收到 15 条一致报告：

~~~text
03 77 41 01 59
~~~

`0x59` 是十进制 89，与驱动显示一致。此前驱动显示 90% 时抓到：

~~~text
03 77 41 01 5A
~~~

`0x5A` 是十进制 90。两次实测确认末字节是电量百分比。`0x77` 与 IN9 PRO V2 实测对应，但其字段名称尚未由公开协议资料确认。

| 偏移 | 当前解释 | 验证情况 |
|---|---|---|
| 0 | Report ID `03` | 两轮实测一致 |
| 1 | 设备类型/型号字段 `77` | IN9 PRO V2 实测，字段含义待确认 |
| 2 | 固定值 `41` | 两轮实测一致 |
| 3 | 固定值 `01` | 两轮实测一致 |
| 4 | 电量百分比 `0..100` | 89% 和 90% 均与官方驱动同步 |

目前没有记录鼠标离线、接收器断连或充电时的报告变化。因此实现只在收到完整且格式匹配的报告时发布电量，不推断充电状态。报告超过 8 秒未更新时视为当前数据过期。

## 参考资料

- 本机 Windows HID 只读抓取：`1D57:FA65`、`MI_02&COL03`、5 字节报告，每约 2 秒上报。
- 官方 INPHIC 驱动截图与同步比对：89% 对应 `0x59`，此前 90% 对应 `0x5A`。
- [Wireless-Device-Battery-Monitor 的 Inphic 实测记录](https://github.com/notjiccu/wireless-device-battery-monitor/blob/main/docs/inphic.md)记录了相同 VID:PID 家族及 5 字节被动上报，但样本来自 IN10 MAX，不能替代本机 IN9 PRO V2 实测。
- [BatteryTray 设备列表](https://github.com/qu1ncky/BatteryTray/blob/main/docs/en/devices.md)列出 IN9 Pro 对应的 Xenta 接收器家族。
