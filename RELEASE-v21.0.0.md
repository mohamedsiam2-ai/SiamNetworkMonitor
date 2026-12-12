# Siam Network Monitor v21.0.0 integrated source candidate

Built on user-confirmed v20.0.0 source, preserving the native dark menus, readable controls, meter transparency, bandwidth attribution rules, existing network-quality, diagnostics and charts.

## Added in v21
- Intelligence Center window available in process table right-click menu.
- Persistent local TCP/UDP endpoint observations with first/last seen, bounded to 5,000 entries, sampled every 10 seconds while the window is open.
- Search by process, protocol, IP and endpoint; CSV export.
- Top applications by **observed connection count**, not bandwidth usage.
- Network adapter/IP/gateway/DNS change events recorded while the window is open; bounded local event log.
- Optional sound alert on observed configuration changes or repeated inspection errors, OFF by default.
- Local data under `%LOCALAPPDATA%\SiamNetworkMonitor`.

## Important scope and accuracy limits
- Connection polling is not packet capture and may miss short connections; PID association reflects the polling moment.
- The new recorder operates while Intelligence Center is open, not as a background Windows service.
- The alert is a basic sound on recorded events, not a full threshold-rule engine.
- No new predictive bandwidth forecasting, interactive timeline, meter graph or verified performance benchmarking in this candidate.
- Existing diagnostic suite, quality window and reporting remain available separately.
- Do not treat v21 as production-ready until Windows build and runtime tests pass.

## Build
Extract entire ZIP, run `BUILD-AND-RUN.cmd`, then right-click a process > Intelligence Center v21.
