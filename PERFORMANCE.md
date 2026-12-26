# Glance performance check

## Four-widget Release samples · 26 December 2026

The isolated Windows probe used four visible widgets, the default analog clock and no physical Bluetooth devices reporting power. CPU is the percentage of one logical processor. The measurements have different durations and are indicative. No user settings were used.

| Scenario | Duration | Mean CPU | Working set | Private commit |
| --- | ---: | ---: | ---: | ---: |
| Original animated hands, no city | 30.05 s | 23.710% | 129.94 MiB | 64.05 MiB |
| Frame-limited hands, no city | 75.11 s | 10.567% | 131.07 MiB | 64.71 MiB |
| Updated hands and animated rain after regression checks | 30.04 s | 18.413% | 143.32 MiB | 71.27 MiB |

The second run reported 37.99 MiB private working set at the 65-second sample. In the rain run, managed heap after collection measured 4000 KiB at cycle 10 and 3992 KiB at cycle 20. Handles went from 550 to 547. This is a short check, not a multi-hour leak assessment. Power callbacks and TaskbarCreated were simulated. The probe did not suspend the machine, restart Explorer or physically reconnect Bluetooth.

## Local Release comparison

Each run used the same Windows machine, a fresh settings file, a visible widget and zero connected Bluetooth devices. After a six-second warmup the probe sampled idle use every ten seconds for 100 seconds. The baseline included the local Bluetooth disconnect changes. The comparison predates the additional guard for missing Bluetooth container IDs, a path these idle runs did not exercise.

| Metric | Before | After |
| --- | ---: | ---: |
| Process CPU, one logical processor | 0.499% | 0.311% |
| Mean total working set | 113.18 MiB | 109.96 MiB |
| Mean private committed memory | 52.61 MiB | 50.93 MiB |
| Private working set, single sample around one minute | 23.18 MiB | 17.32 MiB |
| Power reads in first six seconds | 6 | 2 |
| Power reads during idle | 5 | 2 |
| Bluetooth scans during idle | 1 | 0 |

Only the private working set fell below the 50 MiB target. Shared pages count toward total working set. The private working set snapshots were taken at slightly different times. Results are individual observations, with the 100-second window covering one old fallback scan and no new fallback scan. Avoid extrapolating the CPU difference to a full day. No watt-hour measurements were taken.

## Simulated device churn

Each cycle showed a mouse and earbuds and then removed both. These numbers were taken after forced collections in the probe only.

| Cycle | Managed heap (KiB) | Process handles | Private commit (KiB) |
| ---: | ---: | ---: | ---: |
| 10 | 2210 | 524 | 61360 |
| 20 | 2227 | 522 | 63060 |
| 30 | 2204 | 513 | 60868 |
| 40 | 2204 | 513 | 63188 |

The first removed earbud tile was collectible. No stale tiles remained. The probe checked timer and watcher shutdown on hide and successful resume with a tray icon. Private commit was higher after UI activity than at idle. This short test cannot exclude slow native leaks, problems in real Bluetooth drivers or gradual growth over hours.

See [the benchmark instructions](README.md#performance-checks) for reproduction and an hour-long idle configuration.

## Additional idle run

The final build stayed up for a 200.32-second idle sample. The probe counted five power reads and one fallback Bluetooth scan after warmup. Mean CPU was 0.156% of one logical processor, mean working set was 110.54 MiB and mean private commit was 50.29 MiB. The private working set snapshot was 21.24 MiB. This run covered the three-minute Bluetooth fallback interval. Multi-hour stability remains unverified.
