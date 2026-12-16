# E1 - Stops API goes down (service termination) (resilience off)

**Verdict: HYPOTHESIS DISPROVED**

| | |
|---|---|
| Run | 2026-12-16 07:43:50 UTC, 120 s |
| Fault | The chaos agent kills the stops API process at the start of the fault phase and starts it again at the end. |
| Azure Chaos Studio equivalent | Stop Service / Kill Process (agent-based), Stop App Service, VM Shutdown |
| Gateway resilience | off: plain HTTP client, 10 s timeout, no fallback |
| Load | 20 requests/s, constant arrival rate; 10% of them are cross-tenant probes |
| Hypothesis | While the stops API is down, the gateway keeps answering reads of stops it has served before: failed reads stay under 1% and p(95) under 1000 ms. After the stops API is back, reads stay error-free and most of them are live again. |

## Results by phase

| Phase | Seconds | Reads | Failed | p(50) ms | p(95) ms | Max ms | From cache |
|---|---|---|---|---|---|---|---|
| baseline | 30 | 538 | 0.00% | 1 | 2 | 6 | 0.00% |
| fault | 45 | 793 | 96.22% | 2023 | 2042 | 2103 | 0.00% |
| recovery | 45 | 811 | 0.00% | 1 | 2 | 520 | 0.00% |

Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: 22.

## Hypothesis

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:fault}` | `rate<0.01` | 96.22% | FAIL |
| `read_duration{phase:fault}` | `p(95)<1000` | 2042 ms | FAIL |
| `read_failed{phase:recovery}` | `rate<0.01` | 0.00% | PASS |
| `served_from_cache{phase:recovery}` | `rate<0.25` | 0.00% | PASS |

## Steady state and data safety

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:baseline}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:baseline}` | `p(95)<500` | 2 ms | PASS |
| `tenant_isolation_violations` | `count==0` | 0 | PASS |

The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.
