# FeatherDesk 轻量化开发分支

本分支从 [DeskBox e9185f35](https://github.com/Tianyu199509/DeskBox/commit/e9185f35ac2e4dd3f5a1145c274aa07eca0e4335) 派生，2026-12-22 修改。独立维护，与上游团队无关联或背书关系。源码沿用 [GPL-3.0-only](../LICENSE)，上游作者及归属见 [LICENSING.md](../LICENSING.md)。

## 本轮改动

保留 C#、WinUI 3、Windows Composition、现有原生渲染和 Rust 模块。继续使用原有设置、窗口拓扑、动画曲线、时长与错峰顺序。新的[性能策略](../src/DeskBox/Services/Performance)负责决定何时需要 UI 线程、何时让后台任务等待以及何时允许系统裁剪工作集。

| 场景 | 执行路径 | 保护措施 |
| --- | --- | --- |
| 悬停与展开 | [折叠逻辑](../src/DeskBox/Views/WidgetWindowBase.Collapse.cs)在确定安排悬停展开后才预启动帧时钟。未使用的时钟在悬停延迟加 320 ms 后释放 | 预热每批最多访问 192 个紧急节点或 48 个普通节点。时间预算随显示器刷新率变化，保留原有展开等待上限 |
| 多窗口显隐 | [批处理驱动](../src/DeskBox/Services/WidgetTrayBatchAnimationDriver.cs)在全批没有物理位移且无需等待首帧时，仅调度一次完成回调，等待动画时长加最大错峰延迟 | 仍检查每个窗口的代次。旧计时器不能结束新动画。需要移动真实窗口时沿用共享时钟、按屏限频和批量提交，复用结果数组，失败后逐窗重试 |
| 图标回填 | [图标管线](../src/DeskBox/ViewModels/WidgetViewModel.ItemHydration.cs)在调度与交付时都检查当前组件的收展、全局显隐和[标题栏实际拖动](../src/DeskBox/Views/WidgetWindowBase.Interaction.cs)。暂停时等待信号，取消每 33 ms 的轮询 | 已在执行的请求可以完成。等待者可独立取消。恢复时检查请求代次及当前批次，保留缩略图失败退避 |
| 物理内存 | [裁剪协调器](../src/DeskBox/Services/Performance/WorkingSetTrimCoordinator.cs)串行执行工作集裁剪，一次成功后 30 秒内跳过重复请求。静置计时器避开冷却时间 | 失败可重试，保留原来的活动检查、GC 和缓存清理条件。减少裁剪可能使短期工作集读数升高 |

例如，165 Hz 下每帧约 6.06 ms，紧急预热预算约 3.64 ms，普通预热约 1.52 ms。这是每批的目标时间。单个节点处理和系统调度仍可能使实际耗时超出预算。

## 构建与测试

在 Windows x64 上按仓库的 [global.json](../global.json) 和 [Rust 工具链](../rust-toolchain.toml) 配置开发环境。安装 Visual Studio C++ 生成工具和 Windows SDK 后，在仓库根目录执行以下命令。

```powershell
./scripts/test-featherdesk.ps1
```

[回归脚本](../scripts/test-featherdesk.ps1)优先使用工作区已有的 `.artifacts/dotnet404`，否则使用系统的 `dotnet`。它按锁文件还原依赖，编译 x64 Debug 并运行相关测试组。已有最新构建时可加 `-NoBuild` 仅运行测试。

[策略与调度测试](../tests/DeskBox.Tests/LightweightRuntimeTests.cs)使用可控时钟与模拟回调，覆盖 60、120、165、240 Hz 下的预算、暂停嵌套、取消、旧回调、故障恢复和 DPI 换算。测试不会证明实际呈现流畅度。

## 视觉实验与对照

仅在隔离的 Windows 测试账户或虚拟机中运行开发构建。开发版仍沿用上游的应用标识、数据目录及部分网络服务配置，测试时应隔离网络并使用合成数据。请勿与日常使用的原版共用配置、安装目录或文件整理目录。

1. 固定显示器、DPI、动画曲线、窗口数量和目录内容。分别比较上游基线、分支默认值和短滑动实验。每组先预热，再重复悬停、反向收展、连续显隐、拖动、跨屏、切换标签和滚动大目录。另测静置 15、60 和 300 秒后的首次唤出。
2. 仅在测试进程环境中设置 `FEATHERDESK_COMPOSITION_SLIDE=1`，启动后选择轻滑淡入。此时 [动画控制器](../src/DeskBox/Services/WidgetTrayAnimationController.cs)尝试用合成层位移代替短距离窗口移动。移除变量后重启即恢复默认路径。检查阴影、透明背景、边缘裁剪、指针命中及 100% 到 200% 混合 DPI。移出屏幕和实际拖动仍移动窗口。
3. 在相同构建模式下用 `DESKBOX_PERF_LOG=1` 采集逻辑计时。关注 `TrayCompositionBatch` 的计划与实际完成时间，以及 `TrayAnimation` 的回调和物理提交次数。结合 WPR/WPA 的 DWM、GPU、硬缺页和 CPU 事件比较真实呈现间隔、交互到首帧的 P95 与私有提交量。日志可能包含个人路径，仅保存在本机。
4. 保留独立窗口和原有 XAML 内容。只有当大量折叠组件的窗口开销经测量确实显著时，再评估共享胶囊宿主与 Direct2D 绘制。验证时需覆盖系统拖放、无障碍、置顶层级、跨屏 DPI 与原生阴影。

### 如何读悬停计时

开启性能日志后，[CompactHoverTimeline](../src/DeskBox/Services/Performance/CompactExpansionTrace.cs) 为完成的悬停展开写一行摘要。以安排悬停计时器的时刻为零点，下列时间单位均为毫秒。未观测到的阶段用 `-1` 表示，计算差值前请先排除。中断及取消的样本无完整摘要。

| 字段或差值 | 含义 |
| --- | --- |
| `requestedMs - dwellMs` | 实际触发展开比计划的悬停延迟多花了多久 |
| `preparedMs - requestedMs` | 展开请求到启动动画的准备耗时，含等待布局就绪 |
| `firstCommitMs - requestedMs` | 扣除主动等待后，首次成功提交变化的窗口边界用了多久。瞬时切换可没有该记录 |
| `readyMs - settledMs` | 外壳收展结束到完成内容接入的间隔，后续异步图标和内容淡入仍可能继续 |
| `trimEpoch`、`windows` | 工作集裁剪代次与可见独立窗口数快照，可用来比较回收前后及不同窗口数量的样本 |

## 发布边界

本分支仅供源码开发。发布衍生二进制前需要完成独立应用标识及数据隔离，更换原版图标和品牌资产，移除或替换上游更新、组件目录、提示词及反馈端点，并随附许可证、修改声明与对应源码。没有发布 FeatherDesk 安装包。
