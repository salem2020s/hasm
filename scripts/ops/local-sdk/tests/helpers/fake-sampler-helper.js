'use strict';
// TEST sampler helper (protocol v1). FAKE_SAMPLE is a JSON object merged over a healthy default; FAKE_SAMPLE_MODE=garbage|error simulates misbehaviour.
const base = { ts: new Date().toISOString(), cpu_pct: 10, ram_available_gib: 8, pressure: false, host: { cpu_pct: 20, ram_free_gib: 16, disk_free_gib: 200 } };
process.stdin.setEncoding('utf8');
process.stdin.once('data', () => {
  const m = process.env.FAKE_SAMPLE_MODE;
  if (m === 'garbage') return process.stdout.write('not json\n');
  if (m === 'error') return process.stdout.write(JSON.stringify({ v: 1, status: 'error', error: 'perf counter unavailable' }) + '\n');
  process.stdout.write(JSON.stringify({ v: 1, status: 'ok', ...base, ...(process.env.FAKE_SAMPLE ? JSON.parse(process.env.FAKE_SAMPLE) : {}) }) + '\n');
});
