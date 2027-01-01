# NPS.HecateBattery

NotchPeninsula 的 HECATE G3 MAX 耳机与 INPHIC IN9 PRO V2 鼠标电量插件。项目以 C# 编写，当前测试版本为 **1.8.0**，插件 ID 为 `com.snow.hecatebattery`。

## 功能

- 岛上组件用耳机图标和简约鼠标图标区分设备，电量 ≤ 20% 时用警示红。
- 两个组件共用六种样式：**经典描边**、**彩色胶囊**、**极简细框**、**液位耳机／鼠标**、**环形电量**、**分段数显**。在任一详情页切换「组件样式」时，两边同步更新，重启后保留选择。
- 支持 G3 MAX USB 有线和 2.4G 电量读取。有线读取有效时优先显示 USB 电量，否则回退到 2.4G。两种模式的充电状态均已获实机确认，USB 模式的连接、充电中和已充满均正常显示。充电中时组件显示闪电，详情页显示充电状态。USB 模式可在详情页开启充电识别。
- 支持 INPHIC IN9 PRO V2 USB 直连（`1D57:2277`）和 8K 无线接收器（`1D57:FA65`）。优先使用 USB 电量，拔线后自动回退到有效的接收器报告。充电时组件显示闪电，详情页显示连接方式和充电状态。
- 耳机关机或超出 2.4G 范围时组件**自动隐藏**（按协议链路标志判定，不会误显示 0%）；开机重连后按当前查询模式自动恢复。接收器未插入或无响应时显示 `--`。
- 提供普通模式（每 30 秒查询）与增强模式（每 5 秒查询并监听有线及无线 HID 接口到达、移除）；左键点击组件可手动刷新。增强模式查询更频繁，可能触发异常连接播报，但原因尚未证实。
- 右键展开详情页可查看电量、状态、进度条和上次更新时间，也可切换组件样式。耳机详情页另有手动刷新按钮。
- 电量 ≤ 20% 时弹一条 5 秒低电量提醒。显示充电中时暂停提醒。
- 与官方 HECATE 客户端可同时运行（各自打开设备句柄，偶发被抢占靠重试兜底）。
- 组件样式、查询模式和 USB 充电识别开关持久化到 `%APPDATA%\NotchPeninsula\plugins\com.snow.hecatebattery\settings.json`。旧设置缺少充电识别开关时默认关闭。

## 电量获取原理

该设备不上报标准 HID Battery usage，Windows 设置里看不到电量，因此插件直接与接收器的厂商 HID 集合通信：向 `col03` 集合（Report ID `0xD0`）写一条 64 字节查询报文 `D0 35 BB 00 ...`，接收器约 10 ms 内回 `D0 35 BB 0A 00 FF LL ...`，其中 `FF`（第 6 字节）是链路标志（`01` = 耳机在线，`00` = 耳机关机/超出范围），`LL`（第 7 字节）仅在线时才是电量 0–100。注意**耳机关机时接收器仍然回包**，只是链路标志置 0、`LL` 恒为 0——插件据此把组件自动隐藏，而不是错误地显示 0%。

INPHIC IN9 PRO V2 的 USB 和 8K 接收器均通过 `mi_02&col03` 主动上报 5 字节，插件只读监听。末字节为设备上次测得的电量，前一字节为供电状态。报告已充满时显示 100%。协议与实测范围记录在 [docs/INPHIC_IN9PROV2_PROTOCOL.md](docs/INPHIC_IN9PROV2_PROTOCOL.md)。

完整的报文格式、校验规则、时序参数、已验证的反例与 Win32 实现要点整理在 **[docs/G3MAX_BATTERY_PROTOCOL.md](docs/G3MAX_BATTERY_PROTOCOL.md)** —— 这是一份**通用协议文档**，不绑定本项目，任何语言、任何软件（托盘程序、脚本、其它插件）都可以按它自行实现 G3 MAX 电量读取。

### 参考项目与资料

- **G3 MAX 2.4G 电量与充电字段**来自 HECATE 官方客户端配置、G3 MAX 实机查询和原始回包对照。87% 时插拔外置充电线的回包确认 `report[7]` 的 `0x00`（未充电）和 `0x01`（充电中）；2026-12-12 实机显示 100% 且状态为已充满。 [完整协议、实测记录与字段来源](docs/G3MAX_BATTERY_PROTOCOL.md)
- **Octans（s0ng1v）的 HECATE 协议实现**仅作为 USB 有线接口和查询方式，以及 G5 MAX 充电状态映射的参考。G3 MAX 的 2.4G 协议字段来自本机实测，不是整份移植自 Octans。 [Octans 仓库](https://github.com/s0ng1v/Octans) · [HID 接口筛选](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/engine/family_request.c#L2535-L2586) · [查询与状态解析](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/engine/family_request.c#L2300-L2342)
- **Octans 的电量样式**启发了本插件的三个新增选项。液位耳机参考 Octans 的液位填充，环形电量参考 Nebula 的进度环，分段数显参考 Pulsar 的醒目数字和分段刻度。三款均按灵动岛的横向空间用 SkiaSharp 绘制。 [Octans 托盘样式](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/ui/ui_tray.cpp#L223-L524) · [Octans 面板样式](https://github.com/s0ng1v/Octans/blob/a70b320dc9f0f925c07d7cebf7754b38b16fef22/ui/ui_panel.cpp#L1118-L1235) · [本插件绘制实现](src/UI/HecateWidget.cs)
- **HECATE 官方客户端配置与 G3 MAX 实机抓包**提供了无线协议依据。客户端的 `015_g3max.json` 指向 `mi_03&col03`，实机回包确认了 2.4G 链路标志、电量字段，以及 `report[7]` 的 `0x00`（未充电）和 `0x01`（充电中）。 [G3 MAX 协议与实测记录](docs/G3MAX_BATTERY_PROTOCOL.md)
- **INPHIC IN9 PRO V2 报告字段**来自本机 USB 直连和接收器的 HID 报文，以及官方网页驱动的状态解析。[协议与实测记录](docs/INPHIC_IN9PROV2_PROTOCOL.md)
- **NotchPeninsula 2.2.3 的插件 API**提供组件注册、详情页与 AutoWidth 布局契约。插件使用宿主提供的 SkiaSharp 运行时绘制界面。 [NotchPeninsula 宿主仓库](https://github.com/GEORGEWWWU/NotchPeninsula) · [2.2.3 插件 API 文档](https://github.com/GEORGEWWWU/NotchPeninsula/blob/NPS-v2.2.3/NPS_PluginsAPI.md) · [SkiaSharp 仓库](https://github.com/mono/SkiaSharp)

## 安装（无需本机编译）

安装需要一份与目标 NotchPeninsula 版本兼容的预编译 `NPS.HecateBattery.dll`，可直接从本仓库 `releases/` 目录获取；仓库同时提供全部源代码。

1. 从本仓库 `releases/` 目录取得 `NPS.HecateBattery.dll`，或使用提供构建能力的远程开发平台自行生成。
2. 将 DLL 放入 NotchPeninsula 主程序 exe 同级的 `plugins` 文件夹（例如 `C:\NotchPeninsula\plugins\`），或在宿主的 **设置 → 我的插件** 中导入 DLL。
3. 按宿主提示重启或重新加载插件。
4. 在 **设置 → 显示设置 → 显示内容** 中启用「HECATE 耳机电量」和「INPHIC 鼠标电量」，并调整顺序。

## 硬件要求

- HECATE G3 MAX 耳机，通过 2.4G 接收器（`35BB:A226`）或 USB 直连（`35BB:A225`）。
- INPHIC IN9 PRO V2 鼠标，通过 USB 直连（`1D57:2277`）或 8K 接收器（`1D57:FA65`）。
- Windows 10/11 x64。

## 项目结构

| 文件 | 职责 |
| --- | --- |
| `src/HecateBatteryPlugin.cs` | 插件入口：组件注册、模式化查询调度、低电量提醒、样式切换、生命周期 |
| `src/Hardware/HecateDeviceNotifications.cs` | HECATE HID 接口到达/移除通知，触发后台重查 |
| `src/Core/BatterySnapshot.cs` | 链路状态与不可变电量快照（跨线程交接） |
| `src/Core/PluginSettings.cs` | 组件样式、查询模式与 `%APPDATA%` 设置持久化（失败安全） |
| `src/Hardware/NativeMethods.cs` | Win32 P/Invoke 声明（kernel32 / setupapi / hid） |
| `src/Hardware/HecateHid.cs` | G3 MAX HID 枚举、查询报文、回包校验与解析 |
| `src/Hardware/InphicHid.cs` | IN9 PRO V2 USB 与接收器的电量、充电报告监听与解析 |
| `src/Rendering/PluginFont.cs` | 从宿主取得当前字体（不缓存、不释放） |
| `src/UI/HecateWidget.cs` | G3 MAX 灵动岛折叠态组件（六种样式、百分比和充电标记） |
| `src/UI/InphicWidget.cs` | IN9 PRO V2 折叠态电量组件 |
| `src/UI/HecateDetailPage.cs` | 右键详情页（大号电量、进度条、状态、样式切换与刷新按钮） |
| `src/UI/InphicDetailPage.cs` | IN9 PRO V2 详情页 |
| `docs/G3MAX_BATTERY_PROTOCOL.md` | 通用 G3MAX 电量获取协议说明（面向所有开发者） |
| `docs/INPHIC_IN9PROV2_PROTOCOL.md` | INPHIC IN9 PRO V2 USB 与接收器报告和实测记录 |
| `NPS.HecateBattery.csproj` | 目标框架、宿主项目引用和编译依赖 |
| `releases/NPS.HecateBattery.dll` | 与当前版本对应的预编译产物 |
| `AI_DEVELOPMENT.md` | 供 AI 开发工具接手时阅读的项目约定和远程构建说明 |

## 开发环境说明

项目当前面向 `net10.0-windows10.0.19041.0`。项目文件位于仓库根目录，通过相对路径引用同级的 `NotchPeninsula` 宿主源码工程，因此单独检出本仓库并不能解析完整的编译引用。当前仓库没有包含 CI 构建工作流，预编译产物位于 `releases/` 目录；远程构建所需的目录布局、依赖和注意事项见 [AI_DEVELOPMENT.md](AI_DEVELOPMENT.md)。

本插件以 **NotchPeninsula 正式版 2.2.3** 为目标宿主（对应 tag `NPS-v2.2.3`）。更新宿主兼容性前，请参照对应版本的宿主源码和插件 API 文档。

- [NotchPeninsula 宿主仓库](https://github.com/GEORGEWWWU/NotchPeninsula)
- [NPS-v2.2.3 的插件开发 API 文档](https://github.com/GEORGEWWWU/NotchPeninsula/blob/NPS-v2.2.3/NPS_PluginsAPI.md)

## 版本记录

- **1.8.0（未发布）**：新增 INPHIC IN9 PRO V2 USB 直连电量、充电状态和接收器自动回退。满电状态 `02` 显示为 100% 和「已充满」。
- **1.7.0**：新增 INPHIC IN9 PRO V2 8K 接收器被动电量监听，提供独立岛上组件和详情页，与 HECATE G3 MAX 同时显示。INPHIC 5 字节报告的电量字段已与官方驱动 89% 和 90% 对照。
- **1.6.0**：增加 USB 直连电量读取和 2.4G 外接电源充电识别。详情页统一显示充电中、未充电、已充满或充电状态未知。G3 MAX 已确认 100% 时正常显示已充满。保留原有三款样式，新增液位耳机、环形电量、分段数显。

- **1.5.0**：新增普通/增强查询模式，默认普通模式（30 秒），增强模式保持 1.4.0 的 5 秒轮询和设备通知；模式选择持久化，并在详情页提示增强模式可能伴随异常连接播报，关联原因尚未证实。构建目标为 NotchPeninsula 2.2.3。
- **1.4.0**：查询周期缩短至协议建议的 5 秒下限；监听目标接收器 HID 接口的到达/移除通知，在两次定时查询之间提前安排重查。事件与定时请求合并、单次查询串行执行，自动查询起点至少间隔 5 秒；设备通知不可用时仍按周期查询。连接状态仍以合法 HID 状态帧的链路标志为准，Windows 设备事件不直接代表耳机在线或离线。
- **1.3.0**：适配宿主 2.1.0 框架更新，折叠态组件从老协议 `MeasureWidth` 迁移到 **AutoWidth 协议**（`IAutoWidthWidget`）：`Layout` 用 `WidgetKit` 定宽盒子描述「耳机剪影 + 间距 + 电池」，宽度改由宿主按统一口径测量（内容向上取整 + 两侧 1px 留白），`Draw` 改用 `WidgetKit.ContentRect` 取内容区；耳机关机/超出范围时 `Layout` 返回 `null`（0 宽）自动隐藏，语义与原 `MeasureWidth` 返回 0 一致。组件宽度本就恒定，`WidthVaries` 保持默认 `false`。同时移除 `FontConfig.Changed` 订阅（2.1.0 起宿主在换字体时自行重测插件宽度，插件无需代劳）。
- **1.2.0**：组件视觉重构并新增三种可选样式。岛上组件改为「左侧耳机剪影 + 右侧电池」，电量数字显示在电池内部，宽度恒定不随数字抖动；详情页新增「组件样式」区，可在**经典描边**（白描边电池）/ **彩色胶囊**（强调色描边 + 内衬染色）/ **极简细框**（常态半透明线框，低调不抢眼）之间切换，选择持久化到 `%APPDATA%\NotchPeninsula\plugins\com.snow.hecatebattery\settings.json`，重启保留。
- **1.1.0**：修复耳机关机后组件显示 0% 的问题。现在按状态帧 `report[5]` 链路标志判定连接：收到离线帧立即把岛上组件自动隐藏（开机重连后 ≤ 30 秒恢复），离线帧的电量字节不再被误读；全程不会显示 0%。
- **1.0.0**：首个版本。实现 G3 MAX 2.4G 接收器电量读取（HID 厂商集合 `col03`）、岛上电量组件、右键详情页、30 秒轮询 + 左键手动刷新、低电量提醒（≤20%，滞后 4% 防抖）、连续失败 2 次才切换离线显示；适配 NotchPeninsula 2.0.2（tag `NPS-v2.0.2`）。

## 许可

本项目基于 [MIT License](LICENSE) 开源。
