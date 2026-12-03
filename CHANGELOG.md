# v0.1.6 — native conversion and reliability

- ASUS native conversion only; FFmpeg/FFprobe retained for inspection, decode verification and thumbnails.
- 20 MiB source limit at import, scan and conversion; remove the arbitrary output cap from the MP4 validator and copy wait. Actual device capacity remains unverified.
- Separate terminal vendor callbacks from output validation; release pending-task barrier only after matched completion or a verified new browser instance.
- Continue batches after ordinary failures; report failed items and offer retry. Optional verified CyberView recovery, limited to one restart per batch or rotation attempt. Unknown tasks remain blocked if recovery fails.
- Native cache provenance marker; legacy unknown caches are reconverted, without deleting original files. Conservative stale partial and unreferenced cache cleanup.
- Hourly/startup log maintenance, daily or 5 MiB rotation, four historical logs, seven-day retention, manual log clearing.
- Avoid repeated playback requests for the exact current cache path; suppress transient initialization errors; handle missing scheduled tasks and nullable warning.
- Bilingual UI and docs, version bump, Windows build artifact naming.
- Static checks only in the development environment; Windows compilation, actual device playback above 20 MiB and auto-recovery still require testing.

# v0.1.5

- Public repository preparation: clickable GitHub homepage in About, bilingual READMEs, clean configuration template, release notes and contribution/safety documentation.

- Require administrator privileges via application manifest. Opt-in startup now uses an interactive per-user highest-privilege scheduled task; migrate legacy CWM Run registration after successful registration. Windows UAC and scheduler tests pending.

- Startup now probes the listener and verified process arguments before any CDP attempt; ordinary mode is closed immediately when authorized. Connection retries occur only while waiting for the debug endpoint. Unknown identity/arguments fail closed and PID-specific failures are logged. Windows runtime validation pending.
## UI and localization revision

- Actual grouped settings dialog with accessible rounded switches, vector gear entry and globe beside language.
- Simplified Chinese and English UI resources; live preview with Save/Cancel and persisted preference; localized labels, statuses, tray, application prompts and known backend errors. Raw system/vendor diagnostics may retain original language.
- About author 张三包 / Zhang Sanbao, compact details panel.
- Default 1180 × 1070 DIP, work-area scaling and saved normal-window position. Equal header command widths and existing uniform command grids.
- Unchanged conversion, validation and transport backend. Static XML, resource, event and archive checks only; Windows build and real UI rendering still pending.


- Separate library browsing, playlist editing and rotation selection.
- Filter playlist membership, preserve list order, empty state.
- Sequential next-track display; random hides it.
- White titles, dark scrollbars, aligned commands, vector header icon and multi-size EXE icon.
- Preserve v0.1.4 conversion and transport implementation.
- Consistent 36 DIP action, search, and selection control heights; four equal-width library commands; separate search row; playlist commands aligned with its picker; equal-width operation groups and multiselect guidance.
- Settings, opt-in per-user Windows startup, tray, guarded startup connection, last wallpaper/rotation and view persistence, About dialog.
- Ordinary CyberView cannot be controlled directly. Opt-in compatibility takeover tries graceful close, then terminates only matching installed CyberView processes in the current session if necessary. Existing debug listeners block takeover. No vendor startup task changes.
- Static XAML/project checks and byte comparison of stable backend only; Windows compilation, real UI, startup behavior and hardware playback remain unverified.

# v0.1.4-alpha — source audit and changes

Base: user-supplied v0.1.2 source project. The previous v0.1.3 archive was used as reference; changes are integrated in this full source release, not an incremental patch.

## Evidence and limitations

- All 27 source videos passed the user's independent FFmpeg full-decode test. The same problematic video can be imported in CyberView's UI. A repeated invalid NAL length points to the native processing path or calling workflow, but does not uniquely establish a cause.
- The shipped renderer's full-range invocation explicitly uses start=0 and end=0. This is not itself a defect. Preview timeline frame extraction is performed separately by the official UI; its necessity for the native conversion API is not established. We do not create extra concurrent vendor preview jobs in the experimental backend.
- Previous application code called mediaVideoAdd then waited based on a file stability heuristic and released its lock on timeout without proving the vendor worker had stopped. This permits overlapping native tasks after timeout. Earlier 48-byte MP4 cache is confirmed invalid. These are actual failure-path defects, not proof that either alone causes all NAL errors.

## Changes

- Default conversion moved to independently owned FFmpeg subprocess (explicit decision to avoid the unverified native path while preserving native mode for testing). Probe actual stream metadata, cap output size, retry lower bitrate, verify complete decode, check output codec/pixel format/duration/size, thumbnail generation. All subprocesses support cancellation and timeouts. Prefer current installed FFmpeg over vendor bundled version.
- Native mode: validate preview dimensions against ffprobe, log parameters, poll renderer-side job and actual progress while the asynchronous call runs; require matched terminal progress and returned owned record, then validate stable output. Guard unknown task state persistently across CWM restarts; require a new CyberView debug instance after cancellation or uncertain failure. No unverified native abort method is invoked. Original temporary records retained when safety cannot be established.
- Cache commit rolls back metadata on failed save. Invalid cached files are never sent to hardware by the new processing path. Cancellation cleans incomplete new cache files. Short unique filenames, no vendor source changes.
- Separate stop-after-current and cancel-current buttons; local failure continues batch, native failure stops safely. Window can request cancellation and then close.
- Row selection uses WPF Extended SelectedItems, no row checkbox. All/invert/clear (visible items); remove all selected with confirmation; membership managed using add/remove playlist buttons. Single-item operations only enabled for one row. No auto-selection on import/startup. Source files are not deleted.
- Bottom progress/status area separate from scrollable right panel; wrapped controls and dark dropdown resources; retained existing icon. External playback fallback for Windows local preview failures.

## Verification performed in development environment

- Read uploaded source archive and relevant bundled renderer code; verified full-range start/end convention.
- Parsed XAML and project XML; verified XAML event handler names exist and named elements are unique.
- Executed the local FFmpeg encoding/thumbnail/decoding command on synthetic 1920x462, 60 FPS H.264/AAC input. Output: H.264 High, level 32, 1440x346, yuv420p, 60 FPS, no audio, complete decode passed. This verifies the command, not WPF integration or hardware playback.
- No .NET SDK / Windows WPF runtime available in the development container. Full Windows build, UI, native callback behavior, cancellation integration, and GR801 playback require real-machine verification. Do not interpret this alpha as a confirmed fix of the native decoder defect.
