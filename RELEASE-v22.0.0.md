# Siam Network Monitor v22.0.0 | Integrated Workspace candidate

Based on v21.2.1 with v20 obsolete window removed.

## New
- Unified Workspace v22 from existing native process context menu, linking Network Health, Traffic Analytics, Connections & History, Intelligence Center, Quality Monitoring, Network Diagnostics and Tools. Uses existing windows rather than duplicating probe engines.
- Taskbar meter optional latency readout (1.1.1.1 ICMP, 5-second interval), saved alongside existing meter preferences. Right-click meter > Show latency. OFF by default. Text remains readable independently of background transparency.

## Preserved
- Native dark menus, meter opacity, positioning and resize, existing adapter totals and System/unattributed traffic, network quality, connection recording, alerts, reports, analytics and diagnostic windows.

## Not yet included
- Persistent background service monitoring when all windows are closed, new per-app quota alerts, full taskbar mini-graph, automatic root-cause certainty, speed-test backend, benchmarked performance improvements, fully embedded tabs in main window. The Unified Workspace is a launcher hub, not an in-place migration of every tool.

## Verification
- XML validation and archive integrity checked. Windows .NET 8 build and runtime not available in this environment. Preserve v21.2.1 as rollback until user tests.
