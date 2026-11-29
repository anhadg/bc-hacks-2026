# Bench results: baseline

Generated 2026-11-28 17:46, seeds: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10]

| difficulty | mean | worst | select | drive | aim | fire | safety | robust | shots | good | official safety viol. | strict viol. | val. errors | runtime s |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| easy | 94.22 | 86.14 | 14.64 | 14.74 | 17.69 | 27.15 | 10.00 | 10.00 | 296.0 | 258.1 | 0 | 5846 | 0 | 0.13 |
| medium | 82.07 | 75.54 | 10.37 | 13.08 | 10.17 | 28.45 | 10.00 | 10.00 | 198.4 | 171.5 | 0 | 4983 | 0 | 0.12 |
| hard | 77.55 | 73.60 | 8.90 | 11.88 | 7.76 | 29.00 | 10.00 | 10.00 | 143.8 | 125.4 | 0 | 4401 | 0 | 0.11 |
| ALL | 84.61 | 73.60 | 11.30 | 13.23 | 11.87 | 28.20 | 10.00 | 10.00 | 212.7 | 185.0 | 0 | 15230 | 0 | 0.13 |

Strict violations by type: accel_violation=3182, shots_over_ammo=5782, shot_inside_cooldown=6266
Deterministic reruns: 3/3 identical
Controller crashes: none

Per scenario totals: easy_1=98.97, easy_2=96.44, easy_3=86.77, easy_4=98.83, easy_5=86.14, easy_6=90.71, easy_7=88.23, easy_8=98.90, easy_9=98.56, easy_10=98.65, medium_1=84.93, medium_2=83.12, medium_3=75.54, medium_4=85.74, medium_5=81.75, medium_6=78.20, medium_7=80.96, medium_8=84.98, medium_9=81.69, medium_10=83.76, hard_1=79.31, hard_2=78.04, hard_3=73.60, hard_4=81.52, hard_5=78.03, hard_6=74.59, hard_7=75.77, hard_8=78.82, hard_9=76.22, hard_10=79.57
