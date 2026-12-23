<div align="center">

<img src="src/DeskBox/Assets/featherdesk.png" width="112" height="112" alt="FeatherDesk" />

# FeatherDesk

**把常用文件夹、搜索和随记留在 Windows 桌面上。**

[桌面接管与跨屏布局](docs/Workspace.md) · [使用与开发](README.zh-CN.md) · [性能设计](docs/FeatherDesk.md) · [数据与隐私](PRIVACY.md) · [许可证](LICENSE)

</div>

打开项目时，把资料文件夹和随记放在一起。需要腾出空间时，将它们收进胶囊。鼠标悬停展开，按快捷键一起唤出或隐藏。文件格子直接映射本地目录，文件仍留在原来的位置。

> FeatherDesk 由 shawnlxuan 独立维护，是基于 [DeskBox](https://github.com/Tianyu199509/DeskBox) 的非官方衍生项目，与原作者朱天雨及其团队无关联，也未获得其背书。当前提供开发源码，尚未发布正式安装包。

## 桌面上的工作区

打开「设置 → 桌面接管与布局」，可直接配置桌面映射，展开「虚拟分类」或「布局与预览」。托盘中的「工作区与桌面接管…」也会打开同一页。

| 场景 | 可以做什么 |
| --- | --- |
| 文件整理 | 映射真实文件夹，将相关格子组合成标签组，拖放前可选择操作方式 |
| 桌面接管 | 映射个人和公用桌面，在同一格子中按类型或自定义标签分类，新文件可进入收件箱 |
| 日常记录 | 随手记下想法、管理待办，按需启用剪贴板历史 |
| 多屏布局 | 预览不同屏幕，按有效工作区整体缩放，卡片相撞时自动避让，可恢复基准布局 |
| 快速访问 | 用全局快捷键唤出组件，直接搜索文件和应用 |

## 为什么维护这个分支

高刷新率显示器每帧留给界面的时间很短。FeatherDesk 按显示器刷新率安排展开前的准备工作，在窗口移动时推迟图标回填。对于只改变透明度或缩放的动画，Windows 合成器负责中间帧，应用只安排一次完成通知。

工程沿用 C#、WinUI 3、Windows Composition 和 Rust。当前工作关注交互延迟和常驻开销，实际变化需要在相同布局和显示条件下测量。[设计说明](docs/FeatherDesk.md)列出了测量方法及实验开关。

## 从源码运行

在 Windows x64 安装 [指定的 .NET SDK](global.json)、[Rust MSVC 工具链](rust-toolchain.toml)、Visual Studio C++ 生成工具和 Windows SDK。在 PowerShell 7 中执行以下命令。

```powershell
git clone https://github.com/shawnlxuan/FeatherDesk.git
Set-Location FeatherDesk
./scripts/test-featherdesk.ps1
./scripts/start-featherdesk.ps1
```

日常开发使用 `main`。开发启动器使用单独的用户配置。映射真实文件夹后，移动和删除操作会影响磁盘文件。建议先用测试目录体验。

## 来源与授权

源自 [DeskBox e9185f35](https://github.com/Tianyu199509/DeskBox/commit/e9185f35ac2e4dd3f5a1145c274aa07eca0e4335)，原项目作者为朱天雨（Tianyu Zhu）。2026-12-22 起的修改包括交互调度、资源回收、独立品牌与服务地址。原始版权声明和第三方许可继续保留，衍生源码采用 [GPL-3.0-only](LICENSE)。详见[原项目授权说明](LICENSING.md)。

**English** · FeatherDesk is an independent, unofficial fork of DeskBox for Windows. It groups real folders, notes and search into collapsible desktop widgets. The upstream author does not endorse or maintain this fork. Development happens on `main`. The commands above build, test and launch a local development copy.
