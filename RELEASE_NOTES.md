# Cronox Wallpaper Manager v0.1.6

## English

- ASUS native conversion is now the only encoding engine for better LCD playback compatibility.
- Source files are limited to 20 MiB; converted output is validated without an arbitrary 20 MiB cap.
- Batch failures are isolated; verified completed tasks do not require a restart. Optional automatic recovery for uncertain tasks.
- Cache provenance, safe cleanup, hourly log maintenance, failed-item retry and playback/startup improvements.

Back up your config and wallpapers before upgrading. Existing caches without a native-engine marker will be reconverted. Enable automatic recovery in Settings if desired; it may interrupt CyberView tasks. FFmpeg/FFprobe remain required for validation and thumbnails. Device support remains GR801 / CyberView Portal 1.0.5. Actual playback and recovery must be verified on your hardware.

## 简体中文

- 仅保留华硕原生转码，改善小屏播放兼容性。
- 原始视频上限20 MiB；转换结果不再套用20 MiB上限，仍需完整校验。
- 批量失败隔离、已结束任务无需重启、异常任务可选自动恢复。
- 缓存来源识别、安全清理、每小时日志维护、失败项重试及播放与启动修复。

升级前备份配置及原始壁纸。未标记来源的旧缓存会重新转换。自动恢复可在设置中开启，可能中断官方任务。FFmpeg/FFprobe仍用于验证及缩略图。支持范围仍为GR801 / CyberView Portal 1.0.5，实际播放与恢复请在设备上验证。
