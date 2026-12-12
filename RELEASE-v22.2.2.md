# v22.2.2 - Correct Network Tools Cycle Reset

Network Tools > Data limit > Reset cycle counters now resets the **displayed billing-cycle** Used, Remaining, Forecast, Down and Up values, not only the dashboard session. It saves a per-cycle baseline in data-limit-settings.json and subtracts that baseline from subsequent totals. Historical traffic data is retained intact. The main dashboard session counters are also reset. The reset baseline expires when the billing cycle changes. Forecast displays Collecting data for the first two days after reset. The original main-table Reset session counters action is unchanged.

Windows build and runtime validation required.
