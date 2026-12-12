# v22.2.0 - Session Counter Reset and Memory Controls

- Native dark main application context menu > Reset session counters, with explicit confirmation.
- Resets dashboard session download/upload and per-process session accumulators; historical usage records, adapter OS byte counters and saved reports are never erased.
- Caps the dashboard's in-memory alert row presentation at 1,000 items while preserving the alert engine's underlying history.
- Retains v22.1.0 three-second history aggregation refresh and recycling virtualized tables, and all existing monitoring/meter features.
- Build and runtime performance still require validation on Windows. No measured RAM reduction is claimed.
