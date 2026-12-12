# v22.1.0 Performance and Memory Optimization

Changes:
- Dashboard still samples adapter and per-process traffic every 1 second; no reduction to bandwidth accounting accuracy.
- Database-backed history aggregation for display and alert history is refreshed every 3 seconds instead of every 1 second; changing the selected period refreshes immediately. Alert totals from historical records can lag by up to 3 seconds; live speed alerts remain at 1-second resolution.
- WPF main process and Tools connection tables use recycling virtualization to reduce visual element allocations when scrolling long lists.
- Session connection history window renders at most 1,000 most recent rows, while retaining up to 3,000 observations and exporting all retained entries.
- Existing native dark context menus, taskbar meter, transparency, network intelligence and alerts preserved.

This is a targeted optimization, not a measured claim of lower RAM or CPU. Windows build and runtime validation and before/after benchmarks are required. Keep v22.0.1 as rollback.
