# Upgrade / 更新 v0.1.6

- This full source archive is based on the supplied v0.1.5 GitHub source package, not a checkout of the user-edited repository. The four screenshots added locally later are not included here. Keep your existing `assets/screenshots/*.png` and any other custom images. Both READMEs reference the existing relative screenshot paths.
- 将新版文件覆盖到现有 Git 仓库（不要删除 `.git`，不要删除现有 `assets/screenshots/` 中的图片）。或将旧仓库的实际截图复制到新版工程后使用。
- 关闭 CWM 与 CyberView，备份运行目录下 `config.json`、`wallpapers/`、`cache/`，再编译和迁移。不要将私人运行数据提交到 GitHub。
- Run `dotnet run --project tests/Cwm.CoreSmoke/Cwm.CoreSmoke.csproj -c Release`, then `build.cmd`. The smoke tests exercise MP4 structural guards and log rotation, not the LCD.
- In Settings enable automatic CyberView recovery only if you authorize terminating verified vendor processes when a task is unresolved. Native cancellation still cannot guarantee that the vendor worker stops.
- 旧缓存缺少可靠的来源标识，新版将其视为待转换，不需手动删除。先测试之前超过20 MiB的原生输出及一次故障后的队列续转，再发布 Release。
