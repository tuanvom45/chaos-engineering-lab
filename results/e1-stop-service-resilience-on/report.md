# E1 - Stops API goes down (service termination) (resilience on)

**Verdict: HYPOTHESIS DISPROVED**

| | |
|---|---|
| Run | 2026-12-16 07:46:13 UTC, 120 s |
| Fault | The chaos agent kills the stops API process at the start of the fault phase and starts it again at the end. |
| Azure Chaos Studio equivalent | Stop Service / Kill Process (agent-based), Stop App Service, VM Shutdown |
| Gateway resilience | on (first design): 500 ms attempt timeout, 2 retries with backoff, circuit breaker, 2 s total timeout, fallback to the last good answer of the same tenant |
| Load | 20 requests/s, constant arrival rate; 10% of them are cross-tenant probes |
| Hypothesis | While the stops API is down, the gateway keeps answering reads of stops it has served before: failed reads stay under 1% and p(95) under 1000 ms. After the stops API is back, reads stay error-free and most of them are live again. |

## Results by phase

| Phase | Seconds | Reads | Failed | p(50) ms | p(95) ms | Max ms | From cache |
|---|---|---|---|---|---|---|---|
| baseline | 30 | 547 | 0.00% | 1 | 3 | 19 | 0.00% |
| fault | 45 | 818 | 0.00% | 1 | 1206 | 1810 | 99.88% |
| recovery | 45 | 797 | 0.00% | 2 | 3 | 9 | 5.40% |

Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: 12.

## Hypothesis

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:fault}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:fault}` | `p(95)<1000` | 1206 ms | FAIL |
| `read_failed{phase:recovery}` | `rate<0.01` | 0.00% | PASS |
| `served_from_cache{phase:recovery}` | `rate<0.25` | 5.40% | PASS |

## Steady state and data safety

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:baseline}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:baseline}` | `p(95)<500` | 3 ms | PASS |
| `tenant_isolation_violations` | `count==0` | 0 | PASS |

The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.
