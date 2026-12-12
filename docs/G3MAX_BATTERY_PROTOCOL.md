# HECATE G3 MAX 电量协议与适配指南

本文说明如何读取 HECATE G3 MAX 的电量和供电状态，面向独立桌面工具、插件、脚本及跨平台 HID 实现。协议与特定宿主或 UI 框架无关。

G3 MAX 支持 2.4G 接收器和 USB 有线两种读取路径，两条路径的 USB PID、HID 集合、Report ID 和请求帧不同。两种模式均已在 G3 MAX 上确认电量与充电状态显示。2026-12-12 用户补充确认 USB 模式的连接、充电中和已充满均正常显示，验证记录见第 3 节。

## 1. 接口一览

| 模式 | VID:PID | HID 路径包含 | 集合 | Report ID | 验证状态 |
|---|---|---|---|---|---|
| 2.4G 接收器 | 35BB:A226 | vid_35bb&pid_a226&mi_03&col03# | mi_03&col03 | D0 | 电量、离线和充电有实测回包；100% 已充满显示已确认 |
| USB 有线 | 35BB:A225 | vid_35bb&pid_a225&mi_03&col02# | mi_03&col02 | E0 | 电量读取、连接、充电中和已充满显示已在 G3 MAX 确认 |

Windows HID 接口 GUID 为 4d1e55b2-f16f-11cf-88cb-001111000030。按 HID 路径初筛后，再读取 HID 属性确认 VID、PID。路径匹配忽略大小写。

不要向同一设备的所有集合发送电量请求。无线接收器的 col01 是键盘集合，col02 不响应已验证的无线电量请求，col03 是状态和电量集合，col04 是 LED 集合。USB 有线模式的电量接口是另一 PID 下的 mi_03&col02。

## 2. 2.4G 接收器报文

### 请求

向 35BB:A226 的 mi_03&col03 写一条正好 64 字节的 Output Report：

~~~text
偏移    0    1    2    3    4..63
数据   D0   35   BB   00   00...
~~~

偏移 0 是 Report ID D0。偏移 1、2 必须为固定厂商标记 35 BB，顺序不能交换。已验证请求的偏移 3..63 全为零。报文长度必须正好 64 字节，且包含 Report ID。

### 回包

典型状态帧为 64 字节：

~~~text
偏移    0    1    2    3    4    5    6    7    8...
数据   D0   35   BB   0A   00   LL   PP   CC   ...
~~~

| 偏移 | 含义 | 解释 |
|---|---|---|
| 0 | Report ID | D0 |
| 1..2 | 厂商标记 | 35 BB |
| 3 | 操作码 | 0A，状态/电量帧 |
| 4 | 保留字节 | 已确认状态帧为 00 |
| 5 | 耳机链路标志 | 01 在线，00 耳机关机或超出 2.4G 范围 |
| 6 | 电量 | 在线时的十进制百分比，范围 0..100 |
| 7 | 供电状态 | 在线状态帧中的 00 未充电、01 充电中、02 已充满 |
| 8..63 | 其它数据 | 当前没有稳定解释，不需要用于基本电量读取 |

电量字段直接是百分比值。十六进制字节 0x57 对应十进制 87%，0x64 对应十进制 100%，不要额外换算。

以下两条在线帧是 G3 MAX 实测的完整回包示例。100% 满电行只列出偏移 6、7 的字段值，不代表已保存该次完整原始帧：

~~~text
87%，未充电  D0 35 BB 0A 00 01 57 00 ...
87%，充电中  D0 35 BB 0A 00 01 57 01 ...
100% 满电字段：report[6] = 64，report[7] = 02
~~~

G3 MAX 在 87% 时插入和拔除外置充电线的实机回包如下。变化发生在偏移 7：

~~~text
插入充电线 D0 35 BB 0A 00 01 57 01 01 02 06 01 02 03 ...
拔除充电线 D0 35 BB 0A 00 01 57 00 01 02 06 01 02 03 ...
~~~

2026-12-12 用户反馈 G3 MAX 电量为 100% 时正常显示「已充满」。当前实现将 report[7] == 0x02 显示为已充满。此映射最初参考 HECATE G5 MAX 系列实现。本次确认的是 G3 MAX 上的满电状态显示，没有保存对应的完整十六进制回包。

### 离线状态

耳机关机或离开 2.4G 范围后，接收器依然回复状态帧。偏移 5 变为 00，偏移 6 常为 00。该帧代表耳机离线，不是 0% 电量：

~~~text
D0 35 BB 0A 00 00 00 ...
                  │  └─ 离线占位值，忽略
                  └──── 00 = 耳机离线
~~~

解析时必须先判断偏移 5。只有偏移 5 为 01 时，偏移 6 才是电量，偏移 7 才表示供电状态。在线且电量为 0% 时偏移 5 仍为 01，偏移 6 为 00。

## 3. USB 有线模式

USB 有线设备为 35BB:A225，查询 mi_03&col02。发送 64 字节 Output Report：

~~~text
偏移    0    1    2    3    4    5..63
数据   E0   35   BB   01   00   00...
~~~

偏移 0 为 E0，偏移 1..2 为 35 BB，偏移 3 为 01，偏移 4 为 00。G3 MAX USB 模式已确认可返回电量。

USB 状态帧按偏移 3 的载荷长度和偏移 4 的命令校验，电量在偏移 6，偏移 7 的 00、01、02 分别映射为未充电、充电中和已充满。本项目提供独立的 USB 充电识别开关。这套 USB 接口和状态解析最初参考 Octans 的 HECATE 系列实现。

2026-12-12 用户确认 G3 MAX 在 USB 模式下连接、电量、充电中和已充满均正常显示。此次是设备功能与界面状态的实机确认，没有附带保存各状态的完整原始十六进制帧。已知状态按上述映射解析，未知供电码保留为未知，同时继续显示有效电量。USB 的连接状态通过成功读取合法 USB 状态帧确认。

一台主机同时连接 USB 线和 2.4G 接收器时，应分别查询两条路径。可优先选择返回有效电量的 USB 结果，USB 设备缺失或回包无效时回退到在线的 2.4G 结果。一次 USB 查询失败不能说明无线耳机离线。

## 4. 帧校验与解析流程

无线帧需同时满足：

1. 实际读取字节数不少于所访问的偏移。
2. 偏移 0..2 为 D0 35 BB。
3. 偏移 3 为 0A。
4. 偏移 5 为 00 或 01。00 是合法离线帧。
5. 在线时偏移 6 不超过 100。
6. 仅当偏移 7 存在且其含义已知时才显示供电状态。未知值不得覆盖有效电量。

伪代码：

~~~text
parseWireless(frame):
    require length(frame) >= 7
    require frame[0..2] == D0 35 BB
    require frame[3] == 0A
    require frame[5] == 00 or frame[5] == 01

    if frame[5] == 00:
        return Offline

    require frame[6] <= 100
    power = Unknown
    if length(frame) >= 8 and frame[4] == 00:
        power = parsePower(frame[7])

    return Online(batteryPercent=frame[6], powerState=power)

parsePower(value):
    00 -> Discharging
    01 -> Charging
    02 -> Full
    other -> Unknown
~~~

USB 解析应使用单独的帧校验规则，确认 E0 Report ID、35 BB 厂商标记、USB 状态帧长度、命令和电量范围。不要把无线帧的偏移 3 操作码或偏移 5 链路位直接套用到 USB。

有些其他操作码会在读取窗口中出现，例如 D0 35 BB 07 开头的设备信息帧，以及 D0 35 BB 01 开头的确认帧。它们不是电量帧，校验失败后应继续读，不能误解析。

## 5. 轮询和状态处理

| 项目 | 建议 | 原因 |
|---|---|---|
| 常见响应时间 | 约 10 ms | 实测，留出抖动空间 |
| 单次读取窗口 | 最长 300 ms | 等待合法状态帧 |
| 单接口查询 | 最多 4 次尝试，间隔 100 ms | 每次尝试最长读取 300 ms，单次异步读最多等待 250 ms |
| 自动轮询 | 不短于 5 秒 | 协议间隔下限，不要缩短 |
| 失败查询 | 在后台线程重试 | 不在 UI 或设备通知回调里等待 |
| 同一接口并发 | 一次仅一个查询 | 避免请求和回包交错 |
| 设备到达/移除通知 | 触发重新枚举并查询 | 通知本身不代表耳机在线或离线 |
| 句柄 | 每轮打开、结束后关闭 | 减少长期占用 |
| 与官方客户端并用 | 通常可共存 | 个别读写可能短暂抢占，保留重试 |

读不到有效帧是设备缺失、访问失败或超时，不能显示为 0%。USB 与 2.4G 分别采样时，同一接口的自动查询起点仍须间隔至少 5 秒。一轮轮询先后查询两个接口可能耗时更久。收到合法无线离线帧则是明确离线状态，可以立即显示或隐藏设备组件。Windows HID 到达/移除通知只能排队重枚举和查询，不能代表 USB 电量可读或无线链路在线。设备通知不能替代电量状态帧。

单连接的四次尝试和间隔合计最多约 1.5 秒的读取等待时间，不包含设备枚举和打开句柄的时间。若 USB 和 2.4G 按顺序都查询，完整采样所需时间会更长。

## 6. Windows HID 实现

### 设备枚举

1. 使用 HID 类 GUID 4d1e55b2-f16f-11cf-88cb-001111000030 调用 SetupDiGetClassDevsW，flags 为 DIGCF_PRESENT | DIGCF_DEVICEINTERFACE，即 0x12。
2. 遍历 SetupDiEnumDeviceInterfaces。
3. 使用 SetupDiGetDeviceInterfaceDetailW 读取路径。第一次调用获取所需缓冲区大小。SP_DEVICE_INTERFACE_DETAIL_DATA_W 的 cbSize 在 x64 为 8，在 x86 为 6。
4. 使用不区分大小写的路径过滤分别匹配无线 mi_03&col03 和 USB mi_03&col02。
5. 打开候选接口并使用 HidD_GetAttributes 复核 VID/PID。
6. 忽略无线接收器的 col04 LED 集合，避免写错接口。

### 句柄与异步读取

参考 Win32 实现分别打开读、写句柄，分享标志设为 FILE_SHARE_READ | FILE_SHARE_WRITE：

| 用途 | Desired Access | Share | Flags |
|---|---|---|---|
| 读取 | GENERIC_READ + GENERIC_WRITE | 3 | FILE_FLAG_OVERLAPPED |
| 写入 | GENERIC_READ + GENERIC_WRITE | 3 | FILE_ATTRIBUTE_NORMAL |

这是当前 G3 MAX 参考实现使用的访问权限。若要改用更窄权限，须在目标 Windows 版本和 HID 驱动上分别验证接口能打开、报告可写和输入可读。每次写请求仍需完整 64 字节。

OVERLAPPED 的 Internal、InternalHigh 和 hEvent 必须按指针宽度声明，x64 下为 8 字节。C# 若将前两个字段声明成 32 位整数，会造成结构偏移错误，ReadFile 可能以 ERROR_INVALID_HANDLE (6) 失败。

异步读取建议流程：

~~~text
ResetEvent(event)
start ReadFile(handle, buffer, 64, overlapped)

if read completed immediately:
    return bytesRead

if GetLastError() != ERROR_IO_PENDING:
    return I/O error

if WaitForSingleObject(event, timeout) timed out:
    CancelIoEx(handle, overlapped)
    wait until this overlapped request completes
    return timeout

if GetOverlappedResult(handle, overlapped, wait=false) fails:
    return I/O error

return bytesRead
~~~

当前实现用 CancelIo 取消本线程发起的读取，然后通过 GetOverlappedResult 的等待模式收尾。若改用 CancelIoEx，应指定对应 OVERLAPPED，并同样等待内核 I/O 完成，确认缓冲区不再被使用后再释放。

### hidapi 与其他平台

hidapi 等高层库可以打开筛选后的路径、写入查询帧，并使用带超时的读取接口获取输入报告。确认该库是否要求调用者在缓冲区首字节显式放入 Report ID。有些库会自动处理 Report ID，不要重复添加。

Linux 通常需要 udev 规则开放目标 HID 集合。macOS 的厂商 HID 访问可能受权限或 entitlement 限制。报文格式可以复用，设备发现、权限、Report ID 行为和共享访问仍需在目标系统验证。

## 7. 实测范围与待适配边界

已确认的 G3 MAX 行为：

- 2.4G：VID/PID 35BB:A226，mi_03&col03，Report ID D0。
- USB 有线：VID/PID 35BB:A225，mi_03&col02，Report ID E0。电量读取、连接、充电中和已充满显示均已获 G3 MAX 实机确认。
- 无线状态帧中，偏移 5 为链路标志，偏移 6 为电量，偏移 7 为供电状态。
- 2.4G 状态值 00（未充电）与 01（充电中）有插线、拔线原始回包对照。用户于 2026-12-12 确认 G3 MAX 在 100% 时正常显示已充满，与当前 report[7] == 0x02 映射一致；没有留存该次完整原始帧。
- 离线时接收器仍回包，偏移 5 为 00。其偏移 6 不能解释为电量。
- 自动查询间隔不得短于 5 秒。

USB 状态解析最初参考 HECATE 系列协议，G3 MAX 的连接、电量、充电中和已充满显示现已由用户实机确认。各 USB 状态的完整原始回包尚未留档。其他 HECATE 型号或固件可能使用不同 PID、集合和状态帧，适配时应逐项核对设备身份和报文。

## 8. 适配检查清单

- [ ] 同时验证设备 VID/PID 和 HID 路径集合。
- [ ] 无线查询为 64 字节 D0 35 BB 00 00...；USB 查询为 64 字节 E0 35 BB 01 00...。
- [ ] 按实际读取长度访问帧字段。
- [ ] 校验 Report ID、厂商标记、状态操作码或命令。
- [ ] 电量必须在 0..100。
- [ ] 无线模式先解释偏移 5，再读取电量。
- [ ] 合法离线帧与无响应/超时使用不同状态。
- [ ] 未知供电码显示为未知，不丢弃有效电量。
- [ ] 不要向 LED 集合发送电量查询。
- [ ] 轮询放在后台，单接口串行，并保持不短于 5 秒的自动查询间隔。

## 9. 速查

~~~text
Windows HID GUID  4d1e55b2-f16f-11cf-88cb-001111000030

2.4G
  VID/PID         35BB:A226
  集合            mi_03&col03
  请求            64 bytes: D0 35 BB 00 00 ...
  状态帧          D0 35 BB 0A 00 LINK LEVEL POWER ...
  LINK            report[5]: 01 在线；00 离线
  LEVEL           report[6]: 0..100，仅在线有效
  POWER           report[7]: 00 未充电；01 充电中；02 已充满

USB 有线
  VID/PID         35BB:A225
  集合            mi_03&col02
  请求            64 bytes: E0 35 BB 01 00 ...
  LEVEL           report[6]: 0..100
  POWER           report[7]: 00 未充电；01 充电中；02 已充满
  实机确认        连接、电量、充电中和已充满显示正常

时序
  单次读取窗      最长 300 ms
  单轮重试        最多 4 次，间隔 100 ms
  自动轮询        不短于 5 秒
  并发            同一接口一次一个查询
~~~

## 10. 本仓库参考实现

- 本仓库参考实现：[HecateHid.cs](../src/Hardware/HecateHid.cs)。
- HECATE 官方客户端配置：安装目录下的 data/devices/015_g3max.json 声明 G3 MAX 支持电量，并使用 mi_03&col03。

## 11. 参考资料、协议来源与许可证

不同内容来源如下：

- G3 MAX 2.4G 查询帧、在线/离线字段和电量字段：来自 HECATE 官方客户端中的 G3 MAX 设备配置、对 G3 MAX 接收器的逆向和实机验证。2026-12-01 在 87% 电量下插拔充电线的原始回包列于第 2 节。
- G3 MAX 100% 满电显示：用户于 2026-12-12 在设备上的实测结果。此前 G3 MAX 的 0x02「已充满」映射参考了 HECATE G5 MAX 同系列解析。没有留存这次 G3 MAX 显示已充满时的完整原始回包。
- USB 有线的 PID、集合、E0 请求格式及 HECATE 系列回包处理方式参考 Octans 的 HECATE 系列实现。2026-12-12 用户确认 G3 MAX USB 模式下连接、电量、充电中和已充满均正常显示，完整原始回包尚未留档。
- Windows HID 枚举和 OVERLAPPED 章节：按照 Windows HID/SetupAPI/Kernel32 接口及本项目可运行的 HecateHid.cs 参考实现整理。hidapi 与 Linux/macOS 说明为通用移植建议，不代表已在这些平台验证。

Octans 源码以 GPL-3.0-only 发布，其名称、图标等品牌素材另有独立限制。本文引用 Octans 源码作为协议参考，不包含其源码片段。其他实现者可依据协议字段独立编写实现。若直接复制或改编 Octans 源码后分发，应遵循适用的 GPL 条款，并不要将 Octans 品牌素材当作 GPL 授权内容。

- Octans HECATE USB 接口和 Report ID 筛选：[family_request.c](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/engine/family_request.c#L2535-L2586)。
- Octans HECATE 查询和状态解析：[family_request.c](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/engine/family_request.c#L2300-L2342)。
- Octans G5 MAX 报文样本和状态解析测试：[test_engine.c](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/tests/test_engine.c#L1473-L1498)。
- Octans 开源许可证：[LICENSE](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/LICENSE)。
- Octans 名称与品牌素材政策：[TRADEMARK.md](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/TRADEMARK.md)。
- HECATE 官方客户端配置：安装目录下的 data/devices/015_g3max.json 声明 G3 MAX 支持电量，并使用 mi_03&col03。
