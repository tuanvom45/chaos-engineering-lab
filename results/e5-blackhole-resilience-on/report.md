# E5 - Stops API unreachable (network blackhole) (resilience on)

**Verdict: HYPOTHESIS DISPROVED**

| | |
|---|---|
| Run | 2026-12-16 07:38:20 UTC, 120 s |
| Fault | The chaos agent holds all traffic between the gateway and the stops API without answering, like a firewall that drops packets. |
| Azure Chaos Studio equivalent | NSG Security Rule deny (service-direct), Network Disconnect (agent-based) |
| Gateway resilience | on (first design): 500 ms attempt timeout, 2 retries with backoff, circuit breaker, 2 s total timeout, fallback to the last good answer of the same tenant |
| Load | 20 requests/s, constant arrival rate; 10% of them are cross-tenant probes |
| Hypothesis | When the stops API cannot be reached and calls hang, the gateway fails fast and serves stops it has served before: failed reads stay under 1% and p(95) under 1000 ms. After the network is back, reads stay error-free. |

## Results by phase

| Phase | Seconds | Reads | Failed | p(50) ms | p(95) ms | Max ms | From cache |
|---|---|---|---|---|---|---|---|
| baseline | 30 | 543 | 0.00% | 2 | 4 | 10 | 0.00% |
| fault | 45 | 800 | 0.00% | 1 | 1252 | 1804 | 99.88% |
| recovery | 45 | 808 | 0.00% | 2 | 3 | 4 | 5.20% |

Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: 12.

## Hypothesis

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:fault}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:fault}` | `p(95)<1000` | 1252 ms | FAIL |
| `read_failed{phase:recovery}` | `rate<0.01` | 0.00% | PASS |

## Steady state and data safety

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:baseline}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:baseline}` | `p(95)<500` | 4 ms | PASS |
| `tenant_isolation_violations` | `count==0` | 0 | PASS |

The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.
