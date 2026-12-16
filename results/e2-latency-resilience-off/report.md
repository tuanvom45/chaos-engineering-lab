# E2 - Slow stops API (latency injection) (resilience off)

**Verdict: HYPOTHESIS DISPROVED**

| | |
|---|---|
| Run | 2026-12-16 07:21:32 UTC, 120 s |
| Fault | The chaos agent adds 1500 ms to every request from the gateway to the stops API. |
| Azure Chaos Studio equivalent | Network Latency (agent-based, NetworkLatency-1.2) |
| Gateway resilience | off: plain HTTP client, 10 s timeout, no fallback |
| Load | 20 requests/s, constant arrival rate; 10% of them are cross-tenant probes |
| Hypothesis | When the stops API answers 1500 ms late, the gateway stops waiting for it: failed reads stay under 1% and p(95) under 1000 ms. After the latency is removed, p(95) is back under 500 ms. |

## Results by phase

| Phase | Seconds | Reads | Failed | p(50) ms | p(95) ms | Max ms | From cache |
|---|---|---|---|---|---|---|---|
| baseline | 30 | 546 | 0.00% | 2 | 4 | 11 | 0.00% |
| fault | 45 | 804 | 0.00% | 1513 | 1518 | 1521 | 0.00% |
| recovery | 45 | 825 | 0.00% | 1 | 3 | 1511 | 0.00% |

Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: 11.

## Hypothesis

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:fault}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:fault}` | `p(95)<1000` | 1518 ms | FAIL |
| `read_failed{phase:recovery}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:recovery}` | `p(95)<500` | 3 ms | PASS |

## Steady state and data safety

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:baseline}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:baseline}` | `p(95)<500` | 4 ms | PASS |
| `tenant_isolation_violations` | `count==0` | 0 | PASS |

The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.
