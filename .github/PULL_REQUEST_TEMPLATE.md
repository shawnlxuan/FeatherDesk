## FeatherDesk

请确认目标为 `shawnlxuan/FeatherDesk` 的 `main` 分支。请说明用途、验证步骤和已知限制。参阅[开发说明](../CONTRIBUTING.md)。

---

## Maintainer checklist / 维护者自查

- [ ] `dotnet test .\tests\DeskBox.Tests\DeskBox.Tests.csproj --no-restore --verbosity:minimal -p:Platform=x64` all green
- [ ] Serialization/boundary changes → single-source ratchet updated (`JsonSerializationBaselineContractTests` / `AotCurrentStateInvariantsTests`)
- [ ] `DESKBOX_NATIVE_AOT` files touched → AOT retail publish verified, `packages.lock.json` restored after
- [ ] Drag/drop or `DesktopToastHud` changes → retail AOT build manually drag-tested once (`scripts/publish-aot-retail.ps1`) / 拖拽或桌面 HUD 改动已在零售 AOT 构建下真实拖拽验证一次
- [ ] No personal settings, local paths or private logs are included
- [ ] Docs/version numbers updated if user-visible (changelog, READMEs, freeze counts for UI contract tests)
