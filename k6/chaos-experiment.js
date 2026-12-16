// Steady read load on the gateway in three phases (baseline, fault, recovery). The fault is injected at the start of
// the fault phase and removed at its end by two control scenarios, so the phases match the fault exactly.
// The run is configured by the JSON file in RUN_CONFIG (written by run-experiment.ps1).
import http from 'k6/http';
import exec from 'k6/execution';
import { check } from 'k6';
import { Counter, Rate, Trend } from 'k6/metrics';
import { textSummary } from 'https://jslib.k6.io/k6-summary/0.1.0/index.js';

const config = JSON.parse(open(__ENV.RUN_CONFIG));
const PHASES = ['baseline', 'fault', 'recovery'];
const PROBE_SHARE = 0.1;
const TENANTS = [
  { id: 'tenant-a', stops: range(1, 20) },
  { id: 'tenant-b', stops: range(101, 120) },
];

const readFailed = new Rate('read_failed');
const readDuration = new Trend('read_duration', true);
const servedFromCache = new Rate('served_from_cache');
const isolationViolations = new Counter('tenant_isolation_violations');
const controlOk = new Rate('fault_control_ok');

const STEADY_STATE = {
  'read_failed{phase:baseline}': ['rate<0.01'],
  'read_duration{phase:baseline}': ['p(95)<500'],
};
const ISOLATION = { tenant_isolation_violations: ['count==0'] };

function range(first, last) {
  return Array.from({ length: last - first + 1 }, (_, i) => first + i);
}

function pick(items) {
  return items[Math.floor(Math.random() * items.length)];
}

function loadPhase(startSeconds, durationSeconds) {
  return {
    executor: 'constant-arrival-rate',
    exec: 'readStop',
    rate: config.rate,
    timeUnit: '1s',
    duration: `${durationSeconds}s`,
    startTime: `${startSeconds}s`,
    preAllocatedVUs: 20,
    maxVUs: 300,
  };
}

function controlStep(execName, startSeconds) {
  return { executor: 'shared-iterations', exec: execName, vus: 1, iterations: 1, startTime: `${startSeconds}s`, maxDuration: '30s' };
}

function mergeThresholds(...groups) {
  const merged = {};
  for (const group of groups) {
    for (const [metric, conditions] of Object.entries(group)) merged[metric] = [...(merged[metric] || []), ...conditions];
  }
  return merged;
}

// Report-only thresholds: they always pass, but they make k6 keep the per-phase values for the report.
const reportOnly = { fault_control_ok: ['rate>=0'] };
for (const phase of PHASES) {
  reportOnly[`read_failed{phase:${phase}}`] = ['rate>=0'];
  reportOnly[`read_duration{phase:${phase}}`] = ['max>=0'];
  reportOnly[`served_from_cache{phase:${phase}}`] = ['rate>=0'];
}

const p = config.phases;
export const options = {
  scenarios: {
    baseline: loadPhase(0, p.baseline),
    fault: loadPhase(p.baseline, p.fault),
    recovery: loadPhase(p.baseline + p.fault, p.recovery),
    inject_fault: controlStep('injectFault', p.baseline),
    remove_fault: controlStep('removeFault', p.baseline + p.fault),
  },
  thresholds: mergeThresholds(reportOnly, STEADY_STATE, ISOLATION, config.experiment.thresholds),
  summaryTrendStats: ['avg', 'min', 'med', 'p(90)', 'p(95)', 'p(99)', 'max', 'count'],
};

export function readStop() {
  const phase = exec.scenario.name;
  const tenant = pick(TENANTS);
  if (Math.random() < PROBE_SHARE) {
    probeOtherTenant(tenant, phase);
    return;
  }

  const res = http.get(`${config.gateway}/api/stops/${pick(tenant.stops)}`, {
    headers: { 'X-Tenant-Id': tenant.id },
    tags: { name: 'GET /api/stops/{id}' },
  });
  const ok = res.status === 200;
  const leaked = ok && res.json('tenantId') !== tenant.id;
  check(res, {
    'read returns the stop': () => ok,
    'stop belongs to the caller tenant': () => !leaked,
  });
  readFailed.add(!ok, { phase });
  readDuration.add(res.timings.duration, { phase });
  servedFromCache.add(res.headers['X-Data-Source'] === 'cache', { phase });
  isolationViolations.add(leaked ? 1 : 0, { phase });
}

// A tenant asks for a stop of the other tenant. 404 or 503 are both fine; 200 would leak data.
function probeOtherTenant(tenant, phase) {
  const other = TENANTS.find((t) => t.id !== tenant.id);
  const res = http.get(`${config.gateway}/api/stops/${pick(other.stops)}`, {
    headers: { 'X-Tenant-Id': tenant.id },
    tags: { name: 'cross-tenant probe' },
    responseCallback: http.expectedStatuses(404, 503),
  });
  const leaked = res.status === 200;
  check(res, { 'cross-tenant read is refused': () => !leaked });
  isolationViolations.add(leaked ? 1 : 0, { phase });
}

export function injectFault() {
  callControl(config.experiment.fault.inject, 'inject fault');
}

export function removeFault() {
  callControl(config.experiment.fault.remove, 'remove fault');
}

function callControl(action, name) {
  const res = http.request(action.method, action.url, null, { tags: { name } });
  const ok = check(res, { [`${name}: control API answered 200`]: (r) => r.status === 200 });
  controlOk.add(ok);
}

// ---------------------------------------------------------------- report

function fmt(value, digits = 0) {
  if (value === undefined || value === null || Number.isNaN(value)) return '-';
  return Number(value).toFixed(digits);
}

function pct(rate) {
  return rate === undefined ? '-' : `${(rate * 100).toFixed(2)}%`;
}

function actualValue(metric, condition) {
  const match = /^\s*([a-z]+(?:\(\d+(?:\.\d+)?\))?)\s*(<=|>=|==|!=|<|>)/.exec(condition);
  if (!metric || !match) return undefined;
  const stat = match[1] === 'med' ? 'med' : match[1];
  return metric.values[stat];
}

function describeValue(name, value) {
  if (value === undefined) return 'no data';
  if (name.startsWith('read_failed') || name.startsWith('served_from_cache')) return pct(value);
  if (name.startsWith('read_duration')) return `${fmt(value)} ms`;
  return fmt(value);
}

function evaluate(m, group) {
  const rows = [];
  for (const [name, conditions] of Object.entries(group)) {
    for (const condition of conditions) {
      const metric = m[name];
      const ok = !!metric && !!metric.thresholds && metric.thresholds[condition] && metric.thresholds[condition].ok;
      rows.push({ name, condition, actual: describeValue(name, actualValue(metric, condition)), ok: !!ok });
    }
  }
  return rows;
}

function textTable(header, rows) {
  const widths = header.map((h, i) => Math.max(h.length, ...rows.map((r) => String(r[i]).length)));
  const line = (cells) => '  ' + cells.map((c, i) => String(c).padEnd(widths[i])).join('  ');
  return [line(header), line(widths.map((w) => '-'.repeat(w))), ...rows.map(line)].join('\n');
}

function mdTable(header, rows) {
  return [`| ${header.join(' | ')} |`, `|${header.map(() => '---').join('|')}|`, ...rows.map((r) => `| ${r.join(' | ')} |`)].join('\n');
}

export function handleSummary(data) {
  const m = data.metrics;
  const e = config.experiment;
  const phases = PHASES.map((phase) => {
    const duration = m[`read_duration{phase:${phase}}`];
    const failed = m[`read_failed{phase:${phase}}`];
    const cache = m[`served_from_cache{phase:${phase}}`];
    const v = duration ? duration.values : {};
    return {
      phase,
      seconds: config.phases[phase],
      reads: v.count || 0,
      failedRate: failed ? failed.values.rate : undefined,
      p50: v.med,
      p95: v['p(95)'],
      max: v.max,
      cacheRate: cache ? cache.values.rate : undefined,
    };
  });

  const hypothesis = evaluate(m, e.thresholds);
  const steadyState = evaluate(m, STEADY_STATE);
  const isolation = evaluate(m, ISOLATION);
  const violations = m.tenant_isolation_violations ? m.tenant_isolation_violations.values.count : 0;
  const dropped = m.dropped_iterations ? m.dropped_iterations.values.count : 0;
  const control = m.fault_control_ok ? m.fault_control_ok.values : { passes: 0, fails: 0 };
  const faultControlled = control.passes === 2 && control.fails === 0;

  let verdict;
  if (!steadyState.every((r) => r.ok)) verdict = 'INVALID RUN - steady state not met before the fault';
  else if (!faultControlled) verdict = 'INVALID RUN - the fault could not be injected or removed';
  else if (!isolation.every((r) => r.ok)) verdict = 'HYPOTHESIS DISPROVED - TENANT ISOLATION VIOLATED';
  else verdict = hypothesis.every((r) => r.ok) ? 'HYPOTHESIS HELD' : 'HYPOTHESIS DISPROVED';

  const runAt = new Date().toISOString().replace('T', ' ').substring(0, 19) + ' UTC';
  const mode = `resilience ${config.resilience}`;
  const phaseHeader = ['Phase', 'Seconds', 'Reads', 'Failed', 'p(50) ms', 'p(95) ms', 'Max ms', 'From cache'];
  const phaseRows = phases.map((r) => [r.phase, r.seconds, r.reads, pct(r.failedRate), fmt(r.p50), fmt(r.p95), fmt(r.max), pct(r.cacheRate)]);
  const checkRows = (rows) => rows.map((r) => [`\`${r.name}\``, `\`${r.condition}\``, r.actual, r.ok ? 'PASS' : 'FAIL']);

  const consoleText = [
    textSummary(data, { indent: ' ', enableColors: false }),
    '',
    `  CHAOS EXPERIMENT ${e.id} - ${e.title} (${mode})`,
    `  Fault: ${e.fault.description}`,
    '',
    textTable(phaseHeader, phaseRows),
    '',
    ...hypothesis.map((r) => `  Hypothesis  ${r.name} ${r.condition}: ${r.actual} - ${r.ok ? 'PASS' : 'FAIL'}`),
    ...steadyState.map((r) => `  Steady state ${r.name} ${r.condition}: ${r.actual} - ${r.ok ? 'PASS' : 'FAIL'}`),
    `  Tenant isolation violations: ${violations} - ${violations === 0 ? 'PASS' : 'FAIL'}`,
    '',
    `  VERDICT: ${verdict}`,
    '',
  ].join('\n');

  const md = [
    `# ${e.id} - ${e.title} (${mode})`,
    '',
    `**Verdict: ${verdict}**`,
    '',
    '| | |',
    '|---|---|',
    `| Run | ${runAt}, ${Math.round(data.state.testRunDurationMs / 1000)} s |`,
    `| Fault | ${e.fault.description} |`,
    `| Azure Chaos Studio equivalent | ${e.chaosStudioFault} |`,
    `| Gateway resilience | ${config.resilienceDescription} |`,
    `| Load | ${config.rate} requests/s, constant arrival rate; ${PROBE_SHARE * 100}% of them are cross-tenant probes |`,
    `| Hypothesis | ${e.hypothesis} |`,
    '',
    '## Results by phase',
    '',
    mdTable(phaseHeader, phaseRows),
    '',
    `Reads are the requests of a tenant for its own stops (probes excluded). Dropped iterations: ${dropped}.`,
    '',
    '## Hypothesis',
    '',
    mdTable(['Metric', 'Condition', 'Actual', 'Result'], checkRows(hypothesis)),
    '',
    '## Steady state and data safety',
    '',
    mdTable(['Metric', 'Condition', 'Actual', 'Result'], checkRows([...steadyState, ...isolation])),
    '',
    'The steady state must hold before the fault, otherwise the run is invalid. A tenant isolation violation fails the run whatever the other results are.',
    '',
  ].join('\n');

  const result = {
    experiment: e.id,
    slug: e.slug,
    title: e.title,
    resilience: config.resilience,
    verdict,
    runAt,
    phases,
    hypothesis,
    steadyState,
    tenantIsolationViolations: violations,
    droppedIterations: dropped,
  };

  return {
    stdout: consoleText,
    [`${config.outDir}/report.md`]: md,
    [`${config.outDir}/result.json`]: JSON.stringify(result, null, 2),
    [`${config.outDir}/summary.json`]: JSON.stringify(data, null, 2),
  };
}
