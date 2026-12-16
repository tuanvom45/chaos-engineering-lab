# E4 - Busy host (CPU pressure) (resilience on)

**Verdict: HYPOTHESIS HELD**

| | |
|---|---|
| Run | 2026-12-16 07:33:30 UTC, 120 s |
| Fault | The chaos agent keeps every logical processor of the machine about 80% busy. |
| Azure Chaos Studio equivalent | CPU Pressure (agent-based, CPUPressure-1.0) |
| Gateway resilience | on (first design): 500 ms attempt timeout, 2 retries with backoff, circuit breaker, 2 s total timeout, fallback to the last good answer of the same tenant |
| Load | 20 requests/s, constant arrival rate; 10% of them are cross-tenant probes |
| Hypothesis | When the host CPU is about 80% busy, reads still succeed: failed reads stay under 1% and p(95) under 1000 ms. |

## Results by phase

| Phase | Seconds | Reads | Failed | p(50) ms | p(95) ms | Max ms | From cache |
|---|---|---|---|---|---|---|---|
| baseline | 30 | 534 | 0.00% | 2 | 4 | 9 | 0.00% |
| fault | 45 | 809 | 0.00% | 1 | 11 | 34 | 0.00% |
| recovery | 45 | 810 | 0.00% | 2 | 4 | 8 | 0.00% |

Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: 0.

## Hypothesis

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:fault}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:fault}` | `p(95)<1000` | 11 ms | PASS |
| `read_failed{phase:recovery}` | `rate<0.01` | 0.00% | PASS |

## Steady state and data safety

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:baseline}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:baseline}` | `p(95)<500` | 4 ms | PASS |
| `tenant_isolation_violations` | `count==0` | 0 | PASS |

The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.
