# Chaos engineering: what I learned, and a demo that runs

Author: Tuan Vo Manh · Runs recorded on 16 December 2026

| Part | Where to find it |
|---|---|
| What I learned in the course *Chaos Engineering with Azure Chaos Studio* | [What I learned](#what-i-learned); full notes in [LEARNING-NOTES.md](LEARNING-NOTES.md) |
| A demo that breaks a small multi-tenant service on purpose, and measures what the users see | [The demo](#the-demo) |
| The results of 12 recorded runs | [Results](#results) |
| The evidence of every run: report, video and screenshots | [Evidence](#evidence) |

## Summary

- **12 recorded runs.** Five faults were each tested under one to three gateway configurations and judged against a
  written hypothesis. The faults: the dependency goes down, slows down, returns errors, runs on a busy CPU, or stops
  answering.
- **Without resilience, every fault reached the users.** Up to 96% of reads failed, or reads hung for up to 10 s.
- **The first resilience design hid every error (0% failed reads) but broke the 1 s response-time target** in 3 of
  the 5 experiments. Before the circuit breaker opened, retries made some reads take up to 1.8 s.
- **After I tuned the time budget, every hypothesis held.** The p95 stayed at 702 ms or less during the faults.
- **No data crossed tenants under failure.** All 2,866 cross-tenant probes were refused, and the fallback cache never
  served another tenant's data.

## What I learned

- **The chaos engineering loop:**
  1. Define a measurable steady state.
  2. Write a hypothesis.
  3. Inject one real-world fault.
  4. Observe the result.
  5. Learn, improve the system, and run the experiment again.

  A disproved hypothesis is a finding, not a broken test.
- **How to run experiments safely.** Start outside production with small faults, and limit the blast radius. Give
  every fault a maximum duration and an abort condition. Warn the people who share the environment, and clean up
  afterwards.
- **Azure Chaos Studio concepts:**
  - targets and capabilities;
  - service-direct and agent-based faults;
  - continuous and discrete faults;
  - experiment identities with least-privilege roles;
  - the fault library (latency, CPU pressure, kill process, NSG rules, VM shutdown).
- **Where chaos engineering fits next to QA testing.** It does not replace QA testing; the two answer different
  questions. QA testing shows early in the cycle that the features meet the specification. Chaos experiments show
  what users see when a part fails, and whether the system recovers. They run just before or after a deployment, and
  then periodically. A steady load gives the measurable steady state, and the fault goes on top of it.

The demo repeats the two exercises of the course on one machine: CPU pressure in E4, and blocked network traffic in
E5. It adds three more faults.

## The demo

### What it simulates

- A small platform with two tenants, that is, two customers of the same platform.
- Users call a **gateway**. The gateway reads stops from a **stops API**, and each tenant may read only its own
  stops.
- The demo breaks the stops API on purpose, in five different ways, while simulated users keep calling the gateway.
  It then measures what the users see:
  - how many reads fail;
  - how long the reads take;
  - whether any tenant ever gets another tenant's data.

### What runs

```mermaid
flowchart LR
    k6["k6 steady load<br/>20 requests/s"] --> GW["Stops gateway :5200<br/>Polly pipeline + fallback cache"]
    GW --> PX["Chaos agent proxy :5101"]
    PX --> API["Stops API :5100<br/>tenant-filtered data"]
    CA["Chaos agent control :5199<br/>latency · blackhole · reject · CPU · stop service"] -.controls.-> PX
    CA -.starts / stops.-> API
    k6 -.inject / remove fault.-> CA
    k6 -.inject / remove fault.-> GW
```

| Component | What it does |
|---|---|
| Stops API | Holds 100 stops for each of the two tenants. It returns a stop only to the tenant that owns it; any other tenant gets a 404. |
| Chaos agent | Sits between the gateway and the stops API, and breaks the connection on command. It can kill the stops API, delay, hold or reset its traffic, or make the CPU busy. It plays the part of Azure Chaos Studio. Every fault switches itself off after at most 120 s. |
| Stops gateway | What the users call. It reads stops through the chaos agent. Depending on its configuration (see below), it uses timeouts, retries, a circuit breaker, and a fallback cache that is kept per tenant. |
| k6 | Plays the users, and switches the fault on and off at fixed times. |

All four run on the local machine (`127.0.0.1`), and nothing outside it is touched.

### What happens in one run

A run puts load on the system for 2 minutes. Building and starting the services takes about one more minute.

1. `run-experiment.ps1` builds the code, and starts the stops API, the chaos agent and the gateway.
2. k6 sends **20 requests per second** to the gateway, however slowly the gateway answers. A slow system therefore
   does not reduce the load.
   - Each request reads one stop for tenant A or tenant B. Each tenant always reads the same 20 stops, so the
     gateway's cache is warm after the baseline.
   - One request in ten asks for a stop of the *other* tenant. It must be refused.
3. **Baseline, 0–30 s:** there is no fault. The system must be healthy: fewer than 1% failed reads and a p95 under
   500 ms. Otherwise the run is invalid.
4. **Fault, 30–75 s:** k6 tells the chaos agent to start the fault (in E3, it tells the gateway). The load stays the
   same.
5. **Recovery, 75–120 s:** k6 removes the fault. The system must recover by itself.
6. Every second, the console shows one line about the state of the system (see
   [How to read a recording](#how-to-read-a-recording)).
7. At the end, the runner compares the measurements with the hypothesis, and prints **HYPOTHESIS HELD** or
   **HYPOTHESIS DISPROVED**. It saves the report and the evidence in `results/`.

### The five scenarios

**E1 – The stops API goes down.**
- *How:* the chaos agent kills the stops API process, and starts it again 45 s later.
- *Real-world example:* a crashed service or a failed deployment.
- *Azure Chaos Studio:* Kill Process, Stop Service, VM Shutdown.
- *Hypothesis:* the gateway keeps answering from its cache. Fewer than 1% of reads fail, and the p95 stays under
  1 s. After the restart, fewer than 1% of reads fail, and fewer than 25% of them come from the cache.

**E2 – The stops API is slow.**
- *How:* the chaos agent adds 1,500 ms to every request from the gateway to the stops API.
- *Real-world example:* an overloaded database or a slow network.
- *Azure Chaos Studio:* Network Latency.
- *Hypothesis:* the gateway stops waiting for the slow answers. Fewer than 1% of reads fail, and the p95 stays under
  1 s. After the fault, the p95 is back under 500 ms.

**E3 – The stops API returns errors.**
- *How:* the gateway's own HTTP client turns 30% of its calls to the stops API into 503 responses (a Polly chaos
  strategy).
- *Real-world example:* a dependency that fails some of its requests.
- *Azure Chaos Studio:* no direct equivalent; this fault is injected in code.
- *Hypothesis:* retries hide the errors. Fewer than 1% of reads fail, and the p95 stays under 1 s.

**E4 – The host is busy.**
- *How:* the chaos agent keeps every processor of the machine about 80% busy.
- *Real-world example:* a noisy neighbour, or a batch job running on the same server.
- *Azure Chaos Studio:* CPU Pressure.
- *Hypothesis:* reads still succeed. Fewer than 1% of reads fail, and the p95 stays under 1 s.

**E5 – The stops API cannot be reached.**
- *How:* the chaos agent holds all traffic to the stops API without answering, like a firewall that drops packets.
- *Real-world example:* a wrong firewall or NSG rule, or a network outage.
- *Azure Chaos Studio:* NSG Security Rule deny, Network Disconnect.
- *Hypothesis:* the gateway fails fast and answers from its cache. Fewer than 1% of reads fail, and the p95 stays
  under 1 s. After the fault, fewer than 1% of reads fail.

**Two rules apply to every scenario:**
- The baseline must be healthy.
- No request may return another tenant's data. A violation fails the run, whatever the other results are.

The definitions of the scenarios are in [experiments/](experiments/).

### Three versions of the gateway

Each scenario runs against up to three versions of the gateway, to show what each resilience measure changes:

| Version | Settings |
|---|---|
| `off` | Plain HTTP client with a 10 s timeout, no retry, no fallback |
| `on` (first design) | 500 ms per attempt, 2 retries, circuit breaker, 2 s total timeout, fallback to the last good answer **of the same tenant** |
| `tuned` (after the first results) | The same pipeline with 300 ms per attempt, 1 retry and a 1 s total timeout, so the worst case fits inside the 1 s target |

### How to read a recording

Each recording shows the console of one run:

- **The header** names the experiment, the gateway version, the fault, the hypothesis and the load.
- **One line per second follows.** The lines are green in the baseline, red during the fault, and cyan in the
  recovery. The columns are:
  - **time** and **t+**: the clock time, and the seconds since the load started;
  - **phase** and **fault**: the current phase, and the active fault;
  - **probe**: a read of a tenant-A stop that the runner makes every second, with its HTTP status, its source (`live`
    or `cache`) and its duration;
  - **circuit**: the state of the circuit breaker (`Closed`, `Open` or `HalfOpen`; `n/a` when resilience is off);
  - **stops API**: whether the stops API answers (`up` or `no answer`).
- **The last screen** shows the results by phase, each hypothesis check with PASS or FAIL, the tenant isolation
  result and the verdict.

## Results

The figures are for the fault phase. ✅ means the hypothesis held; ❌ means it was disproved.

| Experiment | `off` | `on` | `tuned` |
|---|---|---|---|
| E1 Stops API goes down | ❌ 96.22% failed | ❌ 0% failed, p95 1,206 ms | ✅ 0% failed, p95 691 ms |
| E2 Slow stops API | ❌ 0% failed, p95 1,518 ms | ❌ 0% failed, p95 1,250 ms | ✅ 0% failed, p95 682 ms |
| E3 Stops API returns errors | ❌ 31.34% failed | ✅ 0% failed, p95 199 ms | not run |
| E4 Busy host | not run | ✅ 0% failed, p95 11 ms | not run |
| E5 Stops API unreachable | ❌ 74.09% failed, p95 10,019 ms | ❌ 0% failed, p95 1,252 ms | ✅ 0% failed, p95 702 ms |

- The steady state held in all 12 runs: 0% failed reads and a p95 of 2–4 ms in the baseline.
- In every run, the recovery phase had 0% failed reads and a p95 of 2–4 ms.
- E3 was not run in `tuned`, because `on` already held.
- E4 ran only with `on`, the default configuration. It checks whether the system keeps working on a busy host, not how
  the gateway versions compare.
- [results/SUMMARY.md](results/SUMMARY.md) has the full table, with links to each run's report, video and dashboard.

### What the experiments showed

#### 1. Without resilience, every fault reached the users

- When the stops API was killed (E1), 96% of reads failed.
- When 30% of calls returned errors (E3), 31% of reads failed.
- When the network held the traffic (E5), reads hung. 74% of them failed at the 10 s client timeout. The rest were
  still waiting when the fault ended, and then succeeded. k6 also had to skip 173 requests, because all of its
  virtual users were waiting.
- With latency (E2), no read failed, but the delay passed straight through to the users (p95 1.5 s).

![E5 with resilience off: during the fault, the probe read gets no answer within its 3 s limit](docs/images/e5-off-during-fault.png)

*E5 with resilience `off`, during the fault: the probe gets no answer, and the stops API does not answer.*

#### 2. The first resilience design removed every error but broke the 1 s target

- With a 500 ms attempt timeout and two retries, a read could spend three attempts plus backoff before it gave up.
- In E1, E2 and E5, the reads in the first seconds of the fault phase took up to 1.8 s, until the circuit breaker
  opened. These slow reads were more than 5% of the phase, so the p95 rose to 1.2–1.25 s.
- After that, the circuit breaker tried the stops API again every 5.5 s, and opened again each time the trial failed.
  The live view shows some of these moments as `HalfOpen`.
- The unit tests did not show this weakness. Only the experiment under load did.

![E2 with resilience on: the first read of the fault phase takes 1,805 ms, then the circuit opens](docs/images/e2-on-during-fault.png)

*E2 with resilience `on`: the first probe of the fault phase takes 1,805 ms, then the circuit opens and the probes are
answered from the cache.*

#### 3. Tuning the time budget fixed it

- The `tuned` version uses a 300 ms attempt timeout, one retry and a 1 s total timeout. These settings keep the
  worst case inside 1 s.
- Every hypothesis held: during the faults, 0% of reads failed, the p95 was 682–702 ms and the maximum was 769 ms.
- The gateway served the last good answer of the same tenant from its cache until the stops API came back.

![E5 with resilience tuned: during the fault, reads are served from the cache and the circuit is open](docs/images/e5-tuned-during-fault.png)

*E5 with resilience `tuned`, during the fault: the probes get a 200 from the cache in 1–3 ms while the circuit is
open.*

#### 4. Tenant isolation held under failure

- 10% of all requests asked for a stop that belongs to the other tenant.
- All 2,866 of these probes were refused: none of them returned the other tenant's stop.
- Every stop that the gateway returned, live or from the cache, belonged to the tenant that asked for it.
- The fallback cache is keyed by tenant, and a unit test covers a fallback request from the other tenant.

#### 5. Retries handled random errors; CPU pressure had no effect at this load

- **E3:** retries recovered almost every 503, and only 1.73% of reads needed the cache. The circuit breaker stayed
  closed for the whole run, because a 30% failure rate is below its 50% threshold.
- **E4:** the p95 rose from 4 ms to 11 ms. The result is valid, but it shows that this load is too light to stress
  the CPU. A real CPU experiment needs a heavier load or a smaller host.

## Evidence

Each run has its own folder in [results/](results/), named `<experiment>-resilience-<version>`.
[results/SUMMARY.md](results/SUMMARY.md) links each run's report, video and dashboard.

| File | What it shows |
|---|---|
| `report.md` | The verdict, the results of each phase, and each hypothesis check with the measured value |
| `recording.mp4` | A screen recording of the whole run, about 2 minutes long |
| `console.png` | The last screen of the run, with the verdict |
| `dashboard.png` | The k6 dashboard: request rate, response time and errors over time |

- The runner also writes raw data next to these files: k6 summary data, service logs, and the interactive k6
  dashboard. This data stays on the machine that ran the demo, and is not part of this repository.
- The three images in this README are stills from the recordings.

## How to run it

**Requirements:**

- Windows
- .NET 9 SDK
- PowerShell 7
- k6 (tested with v2.4.0)
- For recordings: ffmpeg with libx264
- For dashboard screenshots: Microsoft Edge

```powershell
dotnet test                                            # 15 unit tests
./run-experiment.ps1 -Experiment E5 -Resilience tuned  # one run, about 3 minutes
./run-all.ps1                                          # all 12 runs, about 30 minutes
./run-all.ps1 -Record -Ffmpeg C:\tools\ffmpeg.exe      # the same, with screen recordings
```

**Safety:**

- The runner refuses to start if one of the lab ports (5100, 5101, 5199, 5200, 5665) is in use.
- The runner stops only the processes it started.
- Every fault removes itself after at most 120 s, even if the runner dies.
- E4 keeps the whole machine's CPU about 80% busy for 45 s.

## Next steps for a real service

1. **Start in a dev environment with in-code faults.** Polly chaos strategies need no infrastructure. Then move to
   Azure Chaos Studio faults on a sandbox, and to a shared environment only with approval and an agreed time window.
2. **Check every timeout and retry budget against the response-time target.** E1, E2 and E5 show that retries can
   break the target even when users see no errors.
3. **Add cross-tenant probes to every chaos experiment on a multi-tenant system.** A fallback cache is an easy place
   to leak data.
4. **Agree with the team before any run on shared resources.** Agree on the steady-state metrics, the abort
   conditions and the people who are on hand.

## Repository layout

```text
LEARNING-NOTES.md      what I learned in the course, with sources
src/StopsApi/          the dependency: stops of two tenants, every read filtered by tenant
src/ChaosAgent/        TCP proxy and control API: latency, blackhole, reject, CPU pressure, stop service
src/StopsGateway/      the caller: Polly resilience pipeline and a fallback cache keyed by tenant
tests/ChaosLab.Tests/  NUnit unit tests (15)
experiments/           E1–E5: fault, hypothesis and thresholds of each scenario
k6/                    load script: steady load, fault switching, cross-tenant probes, reports
run-experiment.ps1     runs one scenario and prints the verdict
run-all.ps1            runs all 12 runs, then writes results/SUMMARY.md
tools/                 screen recording, dashboard screenshot, summary
results/               evidence of the 12 runs
docs/images/           stills from the recordings, used in this README
```

## Limitations

- **One machine and a loopback network.** The demo shows how the system behaves, not production capacity. Latencies
  in the cloud are much higher.
- **The faults come from a local agent** that plays the part of Azure Chaos Studio.
- **Each configuration was run once.** The figures can vary by a few percent from one run to the next.
- **In E4, k6 shares the busy CPU with the services,** so the measurement itself is affected.
- **The fallback cache can serve stale data.** Whether stale data is acceptable is a business decision.
