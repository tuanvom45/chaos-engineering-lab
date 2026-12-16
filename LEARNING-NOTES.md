# Chaos engineering with Azure Chaos Studio – learning notes

Notes from the course *Chaos Engineering with Azure Chaos Studio* (three videos: introduction, tools overview,
practical exercises), completed with the official documentation listed at the end.

## 1. What chaos engineering is

> Chaos engineering is the practice of experimenting on a system to build confidence in its ability to withstand
> turbulent and unexpected conditions in production.

- It started at Netflix around 2011 with **Chaos Monkey**, a tool that randomly shut down production instances to
  prove the rest of the system kept serving users.
- Three classic ways to introduce chaos:

| Kind | Example from the course | Azure Chaos Studio fault |
|---|---|---|
| Latency injection | A query that takes 110 ms suddenly takes 1,100 ms or 24,000 ms: where do timeouts break the app? | Network Latency (agent) |
| Resource exhaustion | High CPU or memory, a full disk, queue or cache (load testing is a form of it) | CPU / Memory / Disk I/O Pressure (agent) |
| Service termination | Turn off the checkout service: can customers still buy? | VM Shutdown, Stop App Service, Kill Process, Stop Service |

- Phases: **hypothesis → experiment → observe → learn**, then repeat.
- The reference definition (principlesofchaos.org) is more precise:
  1. define a measurable **steady state**;
  2. hypothesise that it holds in both control and experiment;
  3. introduce **real-world events**;
  4. try to **disprove** the hypothesis.

  Advanced principles: run in production when mature, **automate**, and **minimise the blast radius**.

## 2. Chaos engineering and QA testing

| | QA testing | Chaos engineering |
|---|---|---|
| Goal | Prove the system meets its specification; find bugs before users do | Find weaknesses in resilience; build confidence that the system survives and recovers |
| Techniques | Unit, integration, end-to-end, regression tests | Latency injection, resource exhaustion, service termination |
| Method | Scripted, controlled conditions, easy to automate | Deliberately injected failures |
| Environment | Isolated test environments | As close to production as possible |

Chaos engineering does **not** replace QA testing: they answer different questions and complement each other. Load
testing asks "how much load can it take?"; chaos asks "what do users see when a part fails, and does it recover?".
The two combine well: a steady load gives the measurable steady state, the fault is injected on top of it.

## 3. Shift left and shift right

| | Pros | Cons |
|---|---|---|
| **Shift left** (test early) | Cheap early bug fixes, controlled environment, fast feedback | Not realistic (single server, no real load or dependencies); extra environments and QA staff cost money |
| **Shift right** (test late, near production) | Real behaviour under real load, immediate feedback, covers real third-party calls | Risk of an outage; needs monitoring, tooling and people ready to restore; mistakes can cost money |

Use both: QA early in the cycle, chaos experiments just before or after deployment and periodically.

## 4. Technical maturity

An organisation is ready for chaos engineering when it has:

1. comprehensive **monitoring and observability**;
2. **automated**, repeatable experiments;
3. a **controlled environment**: start with non-critical systems and small faults, then grow;
4. a habit of **learning and adapting** from each result.

The pay-off is a more resilient system, less downtime and a better user experience.

## 5. Tools

| Tool | Notes from the course |
|---|---|
| **Azure Chaos Studio** | SaaS inside Azure: nothing to install or deploy, easy to start. In the course version: few templates, no custom or shared templates, basic reporting (details go through Azure Monitor). |
| **Gremlin** | Commercial; rich features (reliability scoring, shared fault library); more work to set up and run. |
| **LitmusChaos** | Open source, CNCF; focused on Kubernetes; UI and CLI; ChaosHub with community experiments; Prometheus-based observability. |

## 6. Azure Chaos Studio concepts

- **Target:** an Azure resource onboarded to Chaos Studio. **Capability:** a fault allowed on that target, for
  example `CPUPressure-1.0` or `SecurityRule-1.0`.
- **Fault types:**
  - **Service-direct** faults act through Azure Resource Manager (NSG rule, App Service stop, Cosmos DB failover…).
  - **Agent-based** faults run inside a VM or scale set through the Chaos agent extension, which needs a
    **user-assigned managed identity** (CPU, memory, network latency, kill process…).
- **Experiment:** selectors (which targets) plus steps. Steps run **in sequence**; branches inside a step run **in
  parallel**; actions are faults or delays (`urn:csci:microsoft:chaosStudio:timedDelay/1.0`, ISO 8601 duration such
  as `PT5M`).
- **Fault behaviour:**
  - **Continuous** faults are removed when their duration ends or the run is cancelled.
  - **Discrete** faults (VM shutdown, Redis reboot, failover) happen once and must be recovered by you.
- **Three layers of permission:**
  1. the user needs rights to create and start experiments (`Microsoft.Chaos/experiments/start/action`);
  2. the **experiment's managed identity** needs a role on each target: *Reader* for agent-based faults, and for
     service-direct faults a role with the fault's actions, for example *Network Contributor* for an NSG rule;
  3. the target and capability must be enabled.

  In the course the "assign permissions automatically" box was left unticked, which caused "cannot be found" errors
  until roles were granted by hand.
- **Workspaces vs Experiments (classic):** Microsoft now recommends **Workspaces** (with a scenario catalog) for new
  resilience tests. Experiments (classic), shown in the course, is the legacy model; the concepts above are the same.
- **Cost:** billed per action-minute (the time faults run), plus the resources used for the test.

## 7. The course exercises

1. Two Windows VMs in one subnet ping each other (about 1 ms); ICMP allowed in the NSG and in Windows Firewall.
2. VMs enabled as agent-based targets (managed identity, optional Application Insights).
3. **Experiment 1 – CPU Pressure 95% on VM2 for 5 minutes.**
   - CPU reached about 89–93%.
   - Ping was not affected.
   - Result: the hypothesis "high CPU does not break ping" held.
4. NSGs enabled as service-direct targets; experiment identity granted access to the NSGs and VMs.
5. **Experiment 2 – NSG Security Rule: deny inbound ICMP, priority 101, 5 minutes on VM2's NSG** (attached to the
   NIC, so only VM2 is affected).
   - Ping VM1 → VM2 timed out; VM2 → VM1 kept working.
   - Result: the hypothesis "this rule stops ping into VM2" held.

The demo in this repository repeats both exercises on one machine and adds three more faults
([README](README.md)):
- E4 puts CPU pressure on the host;
- E5 holds the network traffic to a service, like the NSG deny rule.

## 8. Safety rules for running experiments

1. Start outside production, with small faults, and grow step by step.
2. Know and limit the **blast radius** (one instance, an NSG on a NIC rather than a subnet).
3. Measure the **steady state** before the fault; compare against baselines, SLOs, RTO and RPO.
4. Define **abort conditions**: cancel removes continuous faults, discrete faults need a recovery plan.
5. Warn the people who share the environment; have someone ready to restore.
6. Restrict who can start experiments; give experiment identities least privilege.
7. Record every run and what was learned; clean up lab resources.

## Sources

- Microsoft Learn, Azure Chaos Studio:
  - [overview](https://learn.microsoft.com/en-us/azure/chaos-studio/chaos-studio-overview)
  - [fault library](https://learn.microsoft.com/en-us/azure/chaos-studio/chaos-studio-fault-library)
  - [permissions and security](https://learn.microsoft.com/en-us/azure/chaos-studio/chaos-studio-permissions-security)
  - tutorials: [service-direct CLI](https://learn.microsoft.com/en-us/azure/chaos-studio/chaos-studio-tutorial-service-direct-cli),
    [agent-based CLI](https://learn.microsoft.com/en-us/azure/chaos-studio/chaos-studio-tutorial-agent-based-cli)
- [Azure Well-Architected Framework – RE:08 Testing strategy](https://learn.microsoft.com/en-us/azure/well-architected/reliability/testing-strategy)
- [Principles of Chaos Engineering](https://principlesofchaos.org/)
- [Polly – chaos engineering strategies](https://www.pollydocs.org/chaos/)
