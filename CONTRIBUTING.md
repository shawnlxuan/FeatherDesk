# 参与 FeatherDesk 开发

开发分支为 [shawnlxuan/FeatherDesk 的 main](https://github.com/shawnlxuan/FeatherDesk/tree/main)。提交前请确认目标仓库。原项目的维护者不负责此分支的评审与支持。

1. 按 [README](README.md) 准备 Windows x64 环境。用 `./scripts/test-featherdesk.ps1` 运行有针对性的回归测试。
2. 用 `./scripts/start-featherdesk.ps1` 启动独立开发实例。用测试目录验证布局、快捷键与文件操作。
3. 记录改动范围与验证结果。性能改动请附测试环境、布局、刷新率和对照数据。不要提交个人配置、日志、密钥或本机生成的程序。
4. 保留原始版权声明及第三方许可。开发和分发遵循 [GPL-3.0-only](LICENSE) 和[上游授权说明](LICENSING.md)。不得重新使用上游品牌素材和官方服务端点。

漏洞报告请阅读[安全说明](SECURITY.md)。

## Development

Target `shawnlxuan/FeatherDesk:main`. Follow the [build instructions](README.md), describe how you verified the change and keep personal data out of commits. Preserve upstream attribution and third-party notices. See the [security policy](SECURITY.md) for sensitive reports.
