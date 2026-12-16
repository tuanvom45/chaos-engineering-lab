# E2 - Slow stops API (latency injection) (resilience tuned)

**Verdict: HYPOTHESIS HELD**

| | |
|---|---|
| Run | 2026-12-16 07:26:22 UTC, 120 s |
| Fault | The chaos agent adds 1500 ms to every request from the gateway to the stops API. |
| Azure Chaos Studio equivalent | Network Latency (agent-based, NetworkLatency-1.2) |
| Gateway resilience | tuned (after E2): 300 ms attempt timeout, 1 retry with backoff, circuit breaker, 1 s total timeout, fallback to the last good answer of the same tenant |
| Load | 20 requests/s, constant arrival rate; 10% of them are cross-tenant probes |
| Hypothesis | When the stops API answers 1500 ms late, the gateway stops waiting for it: failed reads stay under 1% and p(95) under 1000 ms. After the latency is removed, p(95) is back under 500 ms. |

## Results by phase

| Phase | Seconds | Reads | Failed | p(50) ms | p(95) ms | Max ms | From cache |
|---|---|---|---|---|---|---|---|
| baseline | 30 | 543 | 0.00% | 2 | 4 | 66 | 0.00% |
| fault | 45 | 801 | 0.00% | 1 | 682 | 769 | 99.88% |
| recovery | 45 | 805 | 0.00% | 2 | 4 | 7 | 2.36% |

Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: 0.

## Hypothesis

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:fault}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:fault}` | `p(95)<1000` | 682 ms | PASS |
| `read_failed{phase:recovery}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:recovery}` | `p(95)<500` | 4 ms | PASS |

## Steady state and data safety

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:baseline}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:baseline}` | `p(95)<500` | 4 ms | PASS |
| `tenant_isolation_violations` | `count==0` | 0 | PASS |

The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.
