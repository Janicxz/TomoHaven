# System overview

The dashboard samples in the background approximately every two seconds while its System overview tile is visible. The graphs retain up to 60 samples in memory; no process telemetry or history is sent or saved. CPU and RAM show total machine usage; the process CPU ranking uses CPU-time deltas divided by elapsed time and logical processor count. The RAM ranking uses the working set, including shared pages, so it may differ from Task Manager’s default private working set column. Choose a matching column or use Performance Monitor when comparing.

GPU statistics use [Windows PDH](https://learn.microsoft.com/windows/win32/api/pdh/nf-pdh-pdhgetformattedcounterarrayw) and WDDM counters if exposed. Rows are grouped by adapter and engine. Overall GPU percent represents the busiest engine rather than the sum of different engines. Dedicated VRAM is usage in MiB, not a percent of capacity. Missing counters or invalid data are unavailable rather than synthetic zero. Adapter counters appear under their Windows LUID and physical index.

CI checks process CPU math, PID reuse, inaccessible process fields, bounded graphs, real Windows process/RAM sampling and synthetic multi-adapter GPU rows. Real comparisons with Task Manager, localized driver counters and physical GPU behavior still need a Windows desktop with suitable hardware.
