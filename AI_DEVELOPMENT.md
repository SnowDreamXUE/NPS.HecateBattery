# AI 开发交接说明

本文档供接手 `NPS.HecateBattery` 的 AI 开发工具阅读。它记录当前代码结构、宿主耦合点、HID 协议边界，以及云环境/用户本机的构建方式。

## Git 工作流与提交规范

所有新功能、Bug 修复和文档变更都遵循下面的流程，在任务分支上修改。**禁止擅自提交或推送。提交和推送分别需要用户明确授权。**

### 开始任务前

1. 先检查工作区和当前分支：`git status --short --branch`。不要覆盖、丢弃或重置用户已有的未提交改动；如果这些改动会影响本任务，应先说明并等待处理方式。
2. 更新基础分支：切换到 `main` 后执行 `git pull --ff-only origin main`。禁止用强制重置覆盖远端或本地改动；如果同步发生冲突，先停止并处理冲突。
3. 从最新的 `main` 创建任务分支，再开始编辑：
   - 新功能：`<prefix>/feat-简短名称`
   - Bug 修复：`<prefix>/fix-简短名称`
   - 文档或维护：`<prefix>/docs-简短名称` 或 `<prefix>/chore-简短名称`
   - `<prefix>` 由团队或所使用的开发工具约定，例如团队缩写、用户名或工具名；不要把某一种工具名称写死为项目唯一前缀。
4. 分支名使用简短、稳定、可读的描述。后续操作都在任务分支上完成，不要直接提交到 `main`。

### 修改过程中

- 先阅读相关源码、`docs/G3MAX_BATTERY_PROTOCOL.md` 和宿主 API 文档，再确定方案；保持改动范围与任务一致，不顺手重构无关代码。
- AI 设计方案、分析记录、临时补丁、截图和调试输出统一放在仓库根目录的 `.ai-work/` 下。这些文件是本地缓存，不属于交付内容，不要 `git add` 或提交。
- 其他工具产生的无关产物也不得进入仓库，包括 `.trae-html-share-packages/`、`.superpowers/`、`.uploads/`、HTML 预览包、截图、日志、PID/状态文件、个人配置、IDE 文件、构建输出和缓存；发现这类内容时应删除或移出工作区，不要提交。
- 只有明确属于项目交付物的源码、文档、资源和经过确认的发布产物才加入暂存区。提交前逐项检查 `git status` 和暂存区，避免使用无法确认内容的批量暂存命令。
- 不要擅自修改或删除用户已有改动；不确定文件是否应纳入任务时，先保留并询问。

### 版本号与测试交付

- 同一个任务在用户验证期间发现问题时，修复、重建 DLL 和重新测试都沿用该任务的版本号。当前任务经用户确认并提交后，后续独立任务才列入下一个版本。版本号按用户指定设置，并同步项目文件、插件入口和文档。
- 只要修改了插件代码，每次交付测试都必须用当前源码远程构建新的可安装 DLL，核对后更新 `releases/NPS.HecateBattery.dll`，并把文件位置交给用户。旧 DLL 和仅有源码的改动都不能作为这次功能的测试交付。
- 插件代码改动提交前，必须已有与待提交源码一致的新 DLL，并经用户安装使用确认。获得用户明确的提交指令后，将对应的源码和 DLL 一起提交。若确认后又修改了插件代码，需重新构建并请用户验证。

### 完成任务前

在提交前完成以下检查：

1. 查看 `git diff`、`git diff --stat` 和 `git status --short`，确认差异只包含本任务内容。
2. 执行 `git diff --check`，修复空白错误；按项目约束进行源码审阅和可用的远程构建/测试。不要在用户本机执行 `dotnet build`、`dotnet test` 或其他本地编译流程。
3. 再次确认 `.ai-work/`、截图、日志、构建目录、个人配置和敏感信息没有进入暂存区。不要使用无法逐项确认内容的 `git add -A`。
4. 确认每个插件代码改动都有与当前源码一致、经用户测试确认的 DLL，并核对用户已明确要求提交。一个提交应表达一个完整目的，避免把未完成方案或无关格式化混入提交。

### 提交信息与后续操作

- 提交信息使用清晰的约定式格式：`<type>(<scope>): <简短摘要>`，例如 `fix(hid): 修复重枚举后缓存路径失效`、`docs(protocol): 补充充电字段抓包结论`。
- `type` 优先使用 `feat`、`fix`、`docs`、`refactor`、`test`、`chore`；摘要说明实际结果，避免使用「更新代码」「一些修改」等无信息描述。必要时在提交正文说明原因、行为变化和验证方式。
- 提交后记录分支名、提交 ID、验证结果和未提交文件状态。只有用户明确要求时才推送、合并、删除分支或改写已有提交。

## 开发约束

- 运行环境为用户本机时，**不要在用户本机执行 `dotnet build`、`dotnet test` 或其他本地编译流程**；应以源码审阅为主，并说明无法在本机验证构建。
- 当前运行环境若是云电脑、CI runner 或用户明确选定的远程构建平台，则应在该环境中自行检查并下载所需的 .NET SDK、宿主源码、NuGet 依赖和其他构建依赖，完成可行的构建与验证；不得把「禁止用户本机编译」误解为「禁止云环境构建」。
- 远程构建后说明构建结果和 DLL 位置。已核对的测试 DLL 放入 `releases/` 交付用户验证。不要提交 `bin/`、`obj/` 或临时构建缓存。
- 仓库当前没有 CI 构建工作流或测试工程；`releases/` 目录中的预编译 DLL 对应最近一次远程构建，不代表每次源码改动都已通过构建或测试。
- 改动宿主接口调用前，先查阅宿主对应版本的官方 API 文档和源码。不要仅凭其他 NotchPeninsula 版本的接口猜测。
- 尽量保持插件仍以单个 `NPS.HecateBattery.dll` 分发；不要把宿主运行时已提供的依赖（`SkiaSharp.dll` 等）复制进插件目录。
- **插件 ID `com.snow.hecatebattery` 发布后不可更改**；入口程序集名 `NPS.HecateBattery` 与之绑定，不要顺手重命名。

## 项目与宿主

- 插件 ID：`com.snow.hecatebattery`
- 当前测试版本：`1.8.0`
- 目标框架：`net10.0-windows10.0.19041.0`（必须与宿主一致）
- 插件入口：`NPS.HecateBattery.HecateBatteryPlugin`（public，实现 `INotchPlugin`）
- 宿主 API 命名空间：`NotchPeninsula.Plugins`；字体与日志在 `NotchPeninsula`（`FontConfig` / `Logger`，非冻结契约，全部 try/catch 包裹）
- 目标宿主版本：**NotchPeninsula 正式版 2.2.3**（GitHub tag `NPS-v2.2.3`，本次构建按用户指定固定到此版本）。

⚠️ **必须按目标 tag 拉取宿主源码，不要用 `main`**：`main` 是未发布的开发版，API 可能继续演进；用非目标 tag 的源码编出的 DLL 放进正式版可能加载失败。2.1.0 起宿主正式支持 AutoWidth：`IAutoWidthWidget`、`WidgetKit` 与 `IPluginHost.GetSlotBudget`；本插件 1.3.0 起已迁移到 `IAutoWidthWidget`，并以 2.2.3 tag 验证构建。

官方参考：

- [NotchPeninsula 仓库](https://github.com/GEORGEWWWU/NotchPeninsula)
- [NPS-v2.2.3 tag](https://github.com/GEORGEWWWU/NotchPeninsula/releases/tag/NPS-v2.2.3)
- 该 tag 内的 `Plugin/PluginApi.cs`、`Plugin/WidgetKit.cs` 与根目录 `NPS_PluginsAPI.md` 是插件 API 的唯一权威来源。
- 若目标版本有对应 tag，应优先使用该 tag 的 API 文档和宿主源码，不要默认 `main` 与已发布版本完全一致。宿主发布新版本后，先 diff 新 tag 的 `PluginApi.cs` 与 `WidgetKit.cs`，确认本仓库用到的成员没有改名/删除，再决定是否重编。

## 当前实现结构

仓库布局如下。`.csproj` 保留在仓库根目录以维持 `..\NotchPeninsula` 相对引用；源码按职责放在 `src/` 子目录，但所有文件统一使用 `NPS.HecateBattery` 命名空间（不随文件夹拆分），跨文件引用无需 using：

```text
NPS.HecateBattery/
├── NPS.HecateBattery.csproj
├── src/
│   ├── HecateBatteryPlugin.cs        # 插件入口：注册、轮询调度、提醒、样式切换、生命周期
│   ├── Core/BatterySnapshot.cs       # LinkState + 不可变电量快照
│   ├── Core/PluginSettings.cs        # WidgetStyle 枚举 + %APPDATA% 设置持久化
│   ├── Hardware/NativeMethods.cs     # Win32 P/Invoke（kernel32/setupapi/hid/cfgmgr32）
│   ├── Hardware/HecateHid.cs         # HID 枚举、查询、回包解析（协议实现）
│   ├── Hardware/HecateDeviceNotifications.cs # HID 接口到达/移除通知
│   ├── Rendering/PluginFont.cs       # 从宿主 FontConfig 取字体（不缓存、不 Dispose）
│   └── UI/
│   │   ├── HecateWidget.cs           # 灵动岛折叠态组件（六种样式）
│   │   └── HecateDetailPage.cs       # 右键详情页（340×299 设计坐标）
├── docs/
│   └── G3MAX_BATTERY_PROTOCOL.md     # 通用 G3MAX 电量获取协议说明（不绑定本项目）
├── releases/
│   └── NPS.HecateBattery.dll          # 预编译分发产物
├── AI_DEVELOPMENT.md
├── README.md
├── LICENSE
└── .gitignore
```

### `src/HecateBatteryPlugin.cs`

实现 `INotchPlugin` 和 `IDisposable`。`Initialize` 读回样式与查询模式，注册组件，并按模式挂刷新定时器；普通模式每 30 秒查询且不注册设备通知，增强模式每 5 秒查询并注册 HID 接口通知。初始查询投递到线程池（**不在 Initialize 里做 HID I/O**，最坏 1.5 s）。自动查询起点至少间隔当前模式周期；手动刷新沿用原有即时请求语义。查询结果写入不可变 `BatterySnapshot` 快照（`Volatile.Read/Write` 交接），状态或电量变化时调 `InvalidateWidgetLayout` 让宿主重测宽度。详情页模式与样式切换共用持久化设置文件。

失败语义：收到合法的 2.4G 离线帧时立即切换到 `Offline` 并隐藏组件。同一连接短暂无响应时，两次失败后显示 `--`；USB 拔出后按新连接发布状态。

低电量提醒：`level <= 20` 且比上次提醒值低 4 以上时发出 5 秒提醒，回到 `> 25` 后重置。显示充电中时暂停低电量提醒。

### `src/Core/BatterySnapshot.cs`

`BatteryReading` 包含电量、`LinkState`、连接方式与供电状态。`BatterySnapshot` 加上更新时间供 UI 读取，后台和渲染线程之间传递不可变快照。

### `src/Core/PluginSettings.cs`

`SettingsStore` 持久化六款样式、普通或增强查询模式，以及 USB 充电识别开关。旧设置缺少查询模式或充电识别开关时默认使用普通模式并关闭 USB 充电识别。

### `src/Hardware/NativeMethods.cs`、`src/Hardware/HecateHid.cs` 与 `src/Hardware/InphicHid.cs`

Win32 P/Invoke 与协议实现。⚠️ `OVERLAPPED.Internal/InternalHigh` 必须声明为 `IntPtr`——写成 `uint` 会在 x64 下让 `hEvent` 偏移错位，所有 `ReadFile` 报 `ERROR_INVALID_HANDLE (6)`。

`HecateHid.Poll` 返回 `BatteryReading`。每轮先查目标 USB 接口，USB 未读到有效电量时再查 2.4G。查询报文、校验、超时和 USB 充电识别说明见 `docs/G3MAX_BATTERY_PROTOCOL.md`。

增强模式用 `HecateDeviceNotifications` 监听目标 USB 及 2.4G HID 接口到达和移除，只投递后台查询。注册失败时继续按 5 秒定时查询。模式切换使旧定时和通知回调失效；注销通知在刷新锁外进行。

`HecateHid.TryParseStatusReport` 按实际读取长度解析，可以脱离 Win32 用样本帧验证。2.4G 离线帧与合法 0% 电量有独立状态，USB 未识别的充电值保留为 `Unknown`。

`InphicHid` 分别只读监听 USB 直连（`1D57:2277`）和 8K 接收器（`1D57:FA65`）的 `MI_02&COL03`。有效的 5 字节报告包含电量与充电状态。每条通路的报告有效期为 8 秒，优先发布有效的 USB 快照，其次是接收器快照。两条通路都没有有效数据时隐藏组件。协议记录在 `docs/INPHIC_IN9PROV2_PROTOCOL.md`。

`ReadFile` 的缓冲区固定到 I/O 收尾。HECATE 读取用 `CancelIo` 取消当前线程发起的操作；INPHIC 监听用 `CancelIoEx` 取消当前 `OVERLAPPED`，随后均通过 `GetOverlappedResult` 等待操作结束。

### `src/Rendering/PluginFont.cs`

宿主字体是共享资源：每次绘制按需现取、不缓存、绝不 `Dispose`；`FontConfig`/`Logger` 是非冻结契约，全部 try/catch，允许永久降级为 Skia 默认字体/无日志。2.1.0 起 AutoWidth 的测量字体由宿主 `WidgetKit.Typeface` 统一；本组件布局全是定宽盒子、不依赖字体，`PluginFont` 只服务 `Draw`，取的档位与 `WidgetKit.Typeface` 一致（SemiBold ↔ `FontConfig.SemiBold`）。

### `src/UI/HecateWidget.cs` 与 `src/UI/HecateDetailPage.cs`

折叠态在经典描边、彩色胶囊、极简细框之外增加液位耳机、环形电量、分段数显。每款通过 `WidgetKit` 申报固定宽度，预留闪电位置。`Draw` 通过 `WidgetKit.ContentRect` 定位，`100%` 超出数字区域时缩小字号。

电量 ≤ 20% 用警示红 `#F05A5A`；耳机关机/超出范围（`Offline`）时 `Layout` 返回 `null`（0 宽）、`Draw` 直接返回，宿主据此自动隐藏组件（不占宽、不绘制、不可命中），开机重连后自动恢复；接收器异常显示灰色 `--`；左键触发一次手动刷新（线程池，不阻塞渲染），右键由宿主展开详情页。

详情页按 340×299 的设计坐标排版，绘制和命中测试共用缩放和居中规则。六款样式分两行排列。2.4G 自动显示充电状态，USB 充电识别开关与之独立。显示充电中时，岛上组件会绘制闪电。

`InphicWidget` 与 `InphicDetailPage` 是独立组件，使用独立快照，不覆盖 HECATE 电量。鼠标组件只在有有效电量报告时显示，充电时显示闪电。详情页展示电量、连接方式、充电状态和最后更新时间。

## 线程与生命周期约定

| 阶段 | 线程 | 约束 |
|---|---|---|
| `Initialize` | 宿主加载线程 | 不做 HID I/O、不阻塞 |
| `ScheduleRefresh` 回调 | 宿主 Timer 线程 | 合并请求并投递后台查询，不阻塞宿主 |
| INPHIC HID 监听 | 每条通路各一个后台线程 | 只读接收 Input Report，加锁选取并发布不可变快照 |
| 设备通知回调 | Windows PnP 回调线程 | 过滤目标 HID 接口并提交请求，不做 HID I/O |
| 手动刷新 | 调用线程 | 请求后台查询；查询进行中直接丢弃 |
| `Layout` / `Draw` | 渲染线程 | `Layout` 只读快照、返回纯盒子（无 I/O、无锁、不耗时）；`Draw` 只读快照 + 绘制 |
| `Dispose` | 卸载线程 | 置 `_disposed`、注销通知、停定时器；在途查询自行结束并关句柄 |

- `SKPaint` 等绘制资源**每帧临时创建、用完即释放**，绝不缓存成字段跨线程复用（否则卸载/热重载时会 `0xC0000005`）。
- 组件被隐藏时插件仍在运行；不能把「岛上看不到」当成卸载。

## HID 协议边界

**35BB:A226 的 G3 MAX 2.4G 接收器**已实测电量、离线、外接电源充电和 100% 已充满显示。满电时没有留存完整原始帧。**35BB:A225 的 USB 直连**已确认电量读取、连接、充电中和已充满均正常显示，2026-12-12 用户补充确认，完整 USB 状态原始帧尚未留档。改动协议行为时同步更新 `docs/G3MAX_BATTERY_PROTOCOL.md`。

**INPHIC IN9 PRO V2 鼠标**在 USB 直连（`1D57:2277`）和 8K 接收器（`1D57:FA65`）上均使用 `MI_02&COL03` 的 5 字节报告。实测观察到无线 `01` 电量帧、USB `03` 充电帧与 USB `02` 满电帧。满电帧可能继续携带旧百分比，应按供电状态显示 100%。协议记录见 `docs/INPHIC_IN9PROV2_PROTOCOL.md`。

## 项目引用与依赖

`NPS.HecateBattery.csproj` 通过相对路径引用 `..\NotchPeninsula\NotchPeninsula.csproj`，并设置 `Private="false"`。SkiaSharp 固定 2.88.8（由宿主运行时提供）且 `ExcludeAssets="runtime"`，仅作编译引用；插件不随带任何宿主已有程序集。

如果远程环境需要构建，两个仓库必须按相对路径并列放置，不能把插件源码放进宿主仓库目录（宿主项目的默认源文件通配可能把插件代码一并编译进宿主）：

```text
工作目录/
├── NotchPeninsula/        # 按目标 tag NPS-v2.2.3 克隆的宿主源码
└── NPS.HecateBattery/      # 本插件仓库
```

```bash
git clone --branch NPS-v2.2.3 --depth 1 https://github.com/GEORGEWWWU/NotchPeninsula.git
```

在云电脑、托管 Windows runner 或其他所选远程开发平台中，先确认或安装 .NET 10 SDK，再进入插件目录构建。`InstallToHostPlugins` 目标会把 DLL 复制到宿主输出目录的 `plugins` 文件夹。若当前环境是用户本机，不要运行下面的构建命令；若当前环境是云电脑或其他授权的远程环境，则应运行并验证构建结果：

```powershell
dotnet build NPS.HecateBattery.csproj -c Release
```

构建产物预期位于 `bin\Release\net10.0-windows10.0.19041.0\NPS.HecateBattery.dll`。生成产物后，先核对它与目标宿主 API/运行时版本匹配，再通过远程平台提供的方式交付，并更新 `releases/` 中的分发 DLL。

Linux/macOS 环境构建说明：csproj 里的 `EnableWindowsTargeting=true` 只作用于本工程，引用的宿主工程不会自动继承，因此非 Windows 上构建必须显式传该属性；宿主工程含 `PublishSingleFile=true`，还会因 RID 解析报 `NETSDK1082`，需一并关闭：

```bash
dotnet build NPS.HecateBattery.csproj -c Release -p:EnableWindowsTargeting=true -p:PublishSingleFile=false -p:SelfContained=false
```

（也可改用 `-r win-x64` 解决 RID 问题，产物位于 `bin/Release/net10.0-windows10.0.19041.0/win-x64/`。）

## 自检清单（交付前）

- `dotnet build -c Release` 0 error；
- DLL 的 `AssemblyName` 与文件名一致（`NPS.HecateBattery`）；
- 源码不含硬编码电量值（如 `96`）、MAC 地址、机器专属路径；
- `HecateWidget` 实现 `IAutoWidthWidget`：`Layout` 只返回 `WidgetKit` 工厂构造的盒子（不自己派生 `Box`），不做 I/O、加锁或耗时计算；隐藏语义用返回 `null` 表达，不用 0 宽盒子；
- `Id` 仍为 `com.snow.hecatebattery`；
- `releases/` 中的 DLL 与当前源码构建产物一致。
