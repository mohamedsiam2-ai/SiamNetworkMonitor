# Siam Network Monitor v21.2.0 Smart Alerts & Network Health

Complete source based on confirmed v21.1.0 checkpoint.

## Included
- New Smart Alerts & Network Health window from the native dark process right-click menu.
- Shared asynchronous sampling cycle for target ICMP, default gateway ICMP, DNS lookup, adapter configuration.
- Configurable target, 2-300 second interval, latency, packet loss, jitter, consecutive failures and notification cooldown.
- 0-100 heuristic health score, explicitly showing Insufficient data before three samples.
- Debounced connectivity, gateway, DNS, latency, loss and jitter incidents with Active/Resolved transitions.
- Adapter configuration change events, persistent bounded event timeline, search, CSV and HTML exports.
- Optional sound notification (OFF by default), cooldown and saved settings.
- Preserves previous traffic analytics, taskbar meter transparency, context menus, connection history, diagnostics and attribution model.

## Important limitations
- Health monitoring runs while this window is open, not as a Windows service.
- The alert mechanism is an optional sound, not Windows toast notifications.
- The network health score is a heuristic. ICMP restrictions can cause false negatives; do not treat a failed ping as proof of internet outage.
- Per-app bandwidth-spike and daily quota alerts, adapter selector, pause/snooze, and fully integrated main dashboard cards are not yet implemented.
- No Windows compile/runtime validation was possible in this environment. Keep v21.1.0 as rollback checkpoint.

## Test
Extract the entire ZIP and run BUILD-AND-RUN.cmd. Right-click a process > Smart Alerts & Network Health v21.2. Confirm build, Start/Stop, thresholds, saved settings, event recovery, and exports.
