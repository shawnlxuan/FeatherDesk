# FeatherDesk 使用与开发

[项目首页](README.md) · [性能验证](docs/FeatherDesk.md) · [数据与隐私](PRIVACY.md)

## 第一次运行

1. 按照[构建步骤](README.md#从源码运行)生成 x64 Debug 版本。运行 `./scripts/start-featherdesk.ps1`。
2. 在系统托盘找到蓝色白羽图标。从菜单打开设置，检查全局快捷键是否与其他程序冲突。
3. 新建文件格子并映射一个测试文件夹。启用胶囊后，分别尝试悬停、展开、拖动和全局显隐。
4. 退出时使用托盘菜单。应用会将窗口布局和偏好保存在启动器显示的配置目录。

当前没有正式安装包。请勿将原项目的安装器或自动更新用于 FeatherDesk。

## 工作区

从设置左侧选择「桌面接管与布局」，或从托盘菜单「工作区与桌面接管…」直接进入这一页。首次使用建议先保存基准布局，再应用智能自适应。桌面接管可单独开启。具体步骤和恢复方法见[工作区指南](docs/Workspace.md)。

## 开发约定

- `main` 是日常开发分支。同步上游时先比较变更，保留本项目的身份、图标和网络边界。
- 主程序为 `FeatherDesk.exe`。源码路径、命名空间、部分辅助模块及协议格式沿用历史名称，方便维护和兼容既有数据。
- 图标源文件位于 [Assets](src/DeskBox/Assets)。主程序直接使用多尺寸 ICO。替换 PNG 后在 Windows PowerShell 中运行 `./scripts/build-featherdesk-icons.ps1`，生成托盘和 Windows 磁贴资源。
- `./scripts/test-featherdesk.ps1` 执行锁定还原、Debug 构建和相关回归测试。添加 `-NoBuild` 可复用当前构建。
- 试验短距离合成位移前，请阅读[视觉验证方法](docs/FeatherDesk.md)。不要用 Debug 结果推断 NativeAOT 零售版性能。

## 衍生关系

FeatherDesk 是基于 [DeskBox](https://github.com/Tianyu199509/DeskBox) 的非官方分支，由 shawnlxuan 独立维护，与原作者及其团队无关联或背书关系。软件源码沿用 [GPL-3.0-only](LICENSE)。原始授权和版权说明保存在 [LICENSING.md](LICENSING.md)。
