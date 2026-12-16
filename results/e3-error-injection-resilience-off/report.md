# E3 - Stops API returns errors (fault injection in code) (resilience off)

**Verdict: HYPOTHESIS DISPROVED**

| | |
|---|---|
| Run | 2026-12-16 07:28:46 UTC, 120 s |
| Fault | The gateway's own Polly chaos strategy turns 30% of its calls to the stops API into 503 responses. |
| Azure Chaos Studio equivalent | No direct equivalent; done in code with the Polly chaos strategy (AddChaosOutcome) |
| Gateway resilience | off: plain HTTP client, 10 s timeout, no fallback |
| Load | 20 requests/s, constant arrival rate; 10% of them are cross-tenant probes |
| Hypothesis | When 30% of the calls to the stops API fail with 503, retries hide the errors from the user: failed reads stay under 1% and p(95) under 1000 ms. |

## Results by phase

| Phase | Seconds | Reads | Failed | p(50) ms | p(95) ms | Max ms | From cache |
|---|---|---|---|---|---|---|---|
| baseline | 30 | 551 | 0.00% | 2 | 3 | 8 | 0.00% |
| fault | 45 | 804 | 31.34% | 2 | 3 | 12 | 0.00% |
| recovery | 45 | 823 | 0.00% | 2 | 3 | 7 | 0.00% |

Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: 0.

## Hypothesis

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:fault}` | `rate<0.01` | 31.34% | FAIL |
| `read_duration{phase:fault}` | `p(95)<1000` | 3 ms | PASS |
| `read_failed{phase:recovery}` | `rate<0.01` | 0.00% | PASS |

## Steady state and data safety

| Metric | Condition | Actual | Result |
|---|---|---|---|
| `read_failed{phase:baseline}` | `rate<0.01` | 0.00% | PASS |
| `read_duration{phase:baseline}` | `p(95)<500` | 3 ms | PASS |
| `tenant_isolation_violations` | `count==0` | 0 | PASS |

The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.
