# v19.2.0 Stage 1: Connection visibility

New: dedicated live TCP/UDP connections and session history window, 10-second asynchronous refresh, first/last seen timestamps, filtering, CSV export, bounded 3,000 entry memory. Uses existing ConnectionInspectorService. Existing Network Intelligence retains on-demand latency, packet loss and jitter testing. The existing app, dark native menus, sorting and taskbar meter are preserved.

Limitations: History is session-only and is not a durable connection audit; connections between polls may be missed. Continuous quality monitoring, network change alerts and predictive analytics are not yet implemented. Windows compilation/runtime validation required.
