'use strict';
// P4a: the Crosswake Island site program (gen.js program 2) over many seeds. For each seed: how often each terrain role
// is found and how big it is, where every site went and how far apart, what failed and why, the walks between the Court
// and every sector, facility-area sizes and generation time; then the program-2 seed checks (the lab's version of P4e).
//   node tools/island-lab/sites-report.js [first seed] [count] [scale] [--out folder] [--workers n]
// Defaults: seeds 1–200 at 100%. Writes report.md, seeds.csv and summary.json to --out (default reports/sites-<time>).
const path = require('path'), fs = require('fs');
const { Worker, isMainThread, parentPort } = require('worker_threads');

// The program checks and their thresholds are in checks.js (programMeasures, CHECKS, P4E), shared with validate.js and the C#
// (SiteProgramMeasures, IslandChecks) since P4e.
const ROLE_FOUND_MIN = 0.97;   // a role found on fewer seeds than this needs a fallback anchor (the P4 gate's 97%)
const BEACH_MIN_CELLS = require('./checks.js').P4E.beachMinCells;

if (!isMainThread) {
  const G = require('./gen.js'), C = require('./checks.js'), D = G._internal.D;
  parentPort.on('message', ({ seed, scale }) => {
    const t0 = process.hrtime.bigint();
    try { parentPort.postMessage(one(G, C, D, seed, scale, t0)); }
    catch (e) { parentPort.postMessage({ seed, error: e.stack || String(e) }); }
  });
  return;
}

function one(G, C, D, seed, scale, t0) {
  const w = G.generate({ seed, scale, program: 2, keepInternals: true });
  const genSec = Number(process.hrtime.bigint() - t0) / 1e9;
  const W = w.works, P = W.program2, sites = W.sites, nx = w.nx, ny = w.ny, cell = w.cell, area = cell * cell / 1e6;
  const court = sites.find(t => t.kind === 'court');
  const SECTOR_SITE = { MEN: 'genetics', VIT: 'orgone', ORC: 'orchard', WTH: 'weather', CHO: 'choir', DRW: 'drowned' };
  const secSite = code => sites.find(t => t.kind === SECTOR_SITE[code]);
  // ---- every check, the site program's included (checks.js) ----
  const S = C.measure(w), R24 = C.reach(w, W.anchorKinds), M = C.programMeasures(w), V = C.validate({ S, R: R24, M });
  const checks = V.failures.map(f => ({ key: f.key, sev: 'Fail', reason: f.reason })).concat(V.warnings.map(f => ({ key: f.key, sev: 'Warn', reason: f.reason })));
  const courtWalk = M.courtWalk, ruinOut = M.ruins, areaKm2 = M.areaKm2, stretches = M.stretches, beachesOk = M.beachesOk;
  const men = secSite('MEN');
  const pads = W.paddocks.map(q => ({ key: q.key, km2: q.km2, fromMen: men ? D.hyp(q.x - men.x, q.y - men.y) / 1000 : 0 }));
  const pen = M.pen, perSector = M.perSector;

  // ---- sites: spacing and distance from the Court ----
  const siteOut = sites.map(t => {
    let nd = 1e30; for (const u of sites) if (u !== t) nd = Math.min(nd, D.hyp(u.x - t.x, u.y - t.y));
    return { kind: t.kind, sector: t.sector || null, h: t.h, fromCourt: D.hyp(t.x - court.x, t.y - court.y) / 1000, nearest: nd / 1000, areaKm2: areaKm2[t.id], major: t.major };
  });
  return {
    seed, genSec, seconds: Number(process.hrtime.bigint() - t0) / 1e9, landKm2: S.landKm2,
    s24: { landPct: 100 * S.landFraction, lowlandPct: 100 * S.lowlandShare, beachPct: 100 * S.beachShare, walkPct: 100 * S.walkableConnectedShare, islets: S.islets, slowestKeyH: R24.slowestMinutes / 60 },
    roles: P.roles, anchors: P.anchors || null, ruins: ruinOut, sites: siteOut, courtWalk, pads, pen, outstations: { chosen: P.outstationCount, placed: P.outstations.length, onRole: P.outstations.filter(o => o.onRole).length, perSector },
    beaches: { stretches: stretches.length, clear: stretches.filter(b => b.clear).length, ok: beachesOk },
    lines: P.lines.map(l => ({ key: l.key, through: l.through, survey: l.survey != null })), adm: P.adm ? { b1Depth: court.h - P.adm.b1z, rivers: P.adm.riverCells, adit: P.adm.ports.some(q => q.kind === 'service adit'), lift: P.adm.ports.some(q => q.kind === 'monorail lift') } : null,
    states: P.states, counts: { caves: W.caves.length, tubes: W.caves.filter(c => c.kind === 'lava tube').length, wrecks: W.wrecks.length, ruins: W.ruins.length, ancient: W.ruins.filter(q => q.era === 'ancient').length, sites: sites.length },
    monorail: W.transit.monorail ? W.transit.monorail.stations.length : 0, tram: W.transit.tram ? W.transit.tram.stops.length : 0, lifts: W.transit.lifts.length,
    checks, passed: !checks.some(c => c.sev === 'Fail'), placementFailures: P.failures
  };
}

// ---------- main: run the seeds, then write the report ----------
const args = process.argv.slice(2), opt = {}, pos = [];
for (let k = 0; k < args.length; k++) { if (args[k].startsWith('--')) opt[args[k].slice(2)] = args[++k]; else pos.push(args[k]); }
const first = pos[0] && pos[0] !== '-' ? Number(pos[0]) : 1, count = pos[1] && pos[1] !== '-' ? Number(pos[1]) : 200, scale = pos[2] && pos[2] !== '-' ? Number(pos[2]) : 100;
const workers = Number(opt.workers || require('os').cpus().length);
const stamp = new Date().toISOString().replace(/[-:]/g, '').replace('T', '-').slice(0, 15);
const out = opt.out || path.join(__dirname, '..', '..', 'reports', 'sites-' + stamp);
main().catch(e => { console.error(e); process.exit(1); });

async function main() {
  console.log(`Site program 2: ${count} seeds from ${first} at ${scale}%, ${workers} at a time`);
  const t0 = Date.now(), results = [], queue = [];
  for (let i = 0; i < count; i++) queue.push((first + i) >>> 0);
  await Promise.all(Array.from({ length: Math.min(workers, count) }, () => new Promise(resolve => {
    const wk = new Worker(__filename);
    const next = () => { if (!queue.length) { wk.terminate(); resolve(); return; } wk.postMessage({ seed: queue.shift(), scale }); };
    wk.on('message', m => { results.push(m); if (results.length % 10 === 0 || results.length === count) console.log(`  ${String(results.length).padStart(4)}/${count}  (${Math.round((Date.now() - t0) / 1000)}s)`); next(); });
    wk.on('error', e => { console.error(e); resolve(); });
    next();
  })));
  results.sort((a, b) => a.seed - b.seed);
  fs.mkdirSync(out, { recursive: true });
  const md = report(results, (Date.now() - t0) / 1000);
  fs.writeFileSync(path.join(out, 'report.md'), md);
  fs.writeFileSync(path.join(out, 'seeds.csv'), csv(results));
  fs.writeFileSync(path.join(out, 'summary.json'), JSON.stringify(results, null, 0));
  console.log('\n' + md.split('\n## ')[0]);
  console.log(`Report: ${path.join(out, 'report.md')}`);
}

// ---------- report ----------
const pct = (a, b) => b ? (100 * a / b).toFixed(1) + '%' : '–';
function q(arr, f) { const a = arr.filter(v => Number.isFinite(v)).sort((x, y) => x - y); if (!a.length) return '–'; const at = p => a[Math.min(a.length - 1, Math.floor(p * (a.length - 1) + 0.5))]; return `${f(a[0])} / ${f(at(0.5))} / ${f(a[a.length - 1])}`; }
const f0 = v => v.toFixed(0), f1 = v => v.toFixed(1), f2 = v => v.toFixed(2);
function report(R, secs) {
  const ok = R.filter(r => !r.error), N = ok.length, L = [];
  const pass = ok.filter(r => r.passed).length;
  const fails = new Map(), warns = new Map();
  ok.forEach(r => r.checks.forEach(c => { const m = c.sev === 'Fail' ? fails : warns; m.set(c.key, (m.get(c.key) || 0) + 1); }));
  L.push(`# Site program 2 with the P4b anchors: ${R.length} seeds from ${first} at ${scale}%`);
  L.push('');
  L.push(`Generated ${N} of ${R.length}; **${pass} of ${N} seeds (${pct(pass, N)}) pass every Fail check**. Failing: ${fails.size ? [...fails].map(([k, v]) => `${k} ${v}`).join(', ') : 'none'}. Warnings: ${warns.size ? [...warns].map(([k, v]) => `${k} ${v}`).join(', ') : 'none'}.`);
  L.push(`Generation in Node ${q(ok.map(r => r.genSec), f2)} s (min / median / max); with the report's measuring ${q(ok.map(r => r.seconds), f2)} s. Run took ${secs.toFixed(0)} s.`);
  R.filter(r => r.error).forEach(r => L.push(`Seed ${r.seed} threw: ${r.error.split('\n')[0]}`));
  L.push('');
  // ---- terrain roles ----
  const role = (name, found, size, serves, fallback, anchored) => ({ name, found, size, serves, fallback, anchored });
  const ruin = (r, id) => r.ruins.find(o => o.id === id);
  const secRole = (r, c) => r.roles['site:' + c] || {};
  const roles = [
    role('Central high ground', r => !!r.roles.high.found, r => r.roles.high.km2, 'The Court, ADM beneath it, the lines\' crossing, the monorail hub', 'A worn tableland or old cone at the centre'),
    role('Prehistoric basin', r => ruin(r, 'RUIN-01').placed, r => r.roles.basin.km2, 'RUIN-01 Unhatched Court', 'A guaranteed basin of minimum size'),
    role('Inland ravine', r => ruin(r, 'RUIN-02').placed, r => r.roles.ravine.km2, 'RUIN-02 House of Borrowed Breath', 'A narrow valley cut into one shield\'s flank'),
    role('Wet river lowland (a river of 1 m³/s or more)', r => secRole(r, 'ORC').onRole && ruin(r, 'RUIN-03').placed, r => r.roles.lowland.km2, 'Glass Orchard, RUIN-03', 'The floodplain anchor (P4b)', true),
    role('High ridge', r => secRole(r, 'WTH').onRole && ruin(r, 'RUIN-04').placed, r => r.roles.ridge.km2, 'Ninth Weather, RUIN-04', 'A summit ridge on the higher shield'),
    role('Sea-cliff coast', r => secRole(r, 'CHO').onRole && ruin(r, 'RUIN-05').placed, r => r.roles.cliff.km2, 'Choir Below, RUIN-05', 'A guaranteed cliff stretch'),
    role('Reef (the reef band and the flat)', r => secRole(r, 'DRW').onRole && ruin(r, 'RUIN-06').placed, r => r.roles.reef.km2, 'Drowned Observatory, RUIN-06', '–'),
    role('Reef flat that dries at low tide', r => ruin(r, 'RUIN-06').placed && ruin(r, 'RUIN-06').approach === 'reef flat at low tide', r => r.roles.reefFlat.km2, 'RUIN-06 on foot at low tide', 'The reef-flat anchor (P4b)', true),
    role('Paddock plains', r => r.pads.length === 5 && r.pads.every(p => p.km2 >= 0.9 * { apato: 9, tyrant: 2.2, ceratopsian: 1.4, crownback: 1.4, hadrosaur: 2.5 }[p.key]), r => r.roles.plains.km2, 'Five paddocks and the raptor pen', 'Guaranteed grassland area')
  ];
  L.push('## Terrain roles: found, how big, and whether a fallback anchor is needed');
  L.push('');
  L.push(`A role counts as found when its site (and its authored ruin, 1.5–6 km from the sector's compound) sits on that ground. A role found on fewer than ${100 * ROLE_FOUND_MIN}% of seeds needs its fallback anchor (P4.4), matching the P4 gate.`);
  L.push('');
  L.push('| Role | Found | Area on the island, km² (min / median / max) | Serves | Verdict |');
  L.push('|---|---|---|---|---|');
  for (const ro of roles) {
    const n = ok.filter(ro.found).length, need = n / N < ROLE_FOUND_MIN;
    L.push(`| ${ro.name} | ${n} of ${N} (${pct(n, N)}) | ${q(ok.map(ro.size), f1)} | ${ro.serves} | ${need ? '**anchor needed:** ' + ro.fallback : ro.anchored ? 'found with ' + ro.fallback.replace(/^The /, 'the ') : 'no anchor'} |`);
  }
  L.push('');
  L.push(`- Central high ground: Court height ${q(ok.map(r => r.roles.high.h), f0)} m; distance from the template centre (the saddle's midpoint) ${q(ok.map(r => r.roles.high.fromCentre / 1000), f1)} km.`);
  L.push(`- Prehistoric basin: crater basin ${q(ok.map(r => r.roles.basin.craterKm2), f1)} km² of it; the rest are enclosed valleys (50 m or more below the 1.5 km mean).`);
  L.push(`- Wet river lowland: largest single patch ${q(ok.map(r => r.roles.lowland.largestKm2), f2)} km².`);
  L.push(`- Anchors (P4b): the floodplain covers ${q(ok.map(r => r.anchors && r.anchors.floodplain ? r.anchors.floodplain.km2 : NaN), f1)} km² along ${q(ok.map(r => r.anchors && r.anchors.floodplain ? r.anchors.floodplain.riverCells * 0.128 : NaN), f1)} km of river cells; the reef flat ${q(ok.map(r => r.anchors && r.anchors.reefFlat ? r.anchors.reefFlat.km2 : NaN), f1)} km²; missing: floodplain on ${ok.filter(r => !r.anchors || !r.anchors.floodplain).length} seeds, reef flat on ${ok.filter(r => !r.anchors || !r.anchors.reefFlat).length}.`);
  L.push(`- Sea-cliff coast: largest stretch ${q(ok.map(r => r.roles.cliff.largestKm2), f2)} km². Ridge: largest patch ${q(ok.map(r => r.roles.ridge.largestKm2), f1)} km².`);
  const r6 = ok.map(r => ruin(r, 'RUIN-06')).filter(o => o.placed);
  L.push(`- RUIN-06: ${r6.filter(o => o.approach === 'reef flat at low tide').length} of ${r6.length} placed perimeters are reached across the reef flat at low tide; ${r6.filter(o => o.approach === 'causeway').length} need a causeway${r6.some(o => o.approach === 'causeway') ? ` (${q(r6.filter(o => o.approach === 'causeway').map(o => o.causewayM), f0)} m)` : ''}.`);
  L.push('');
  L.push('How each sector compound was placed (role = on its own ground with its ruin\'s ground in reach):');
  L.push('');
  L.push('On its role: MEN, beside paddock plains (the paddocks themselves are measured above); VIT, in the caldera (the old orgone ground); ORC, WTH, CHO and DRW on their roles (DRW and CHO within 600 m of the reef band and the cliff).');
  L.push('');
  L.push('| Sector | Role | Fallback | Role, ruin ground out of reach | Fallback, ruin ground out of reach | On its role |');
  L.push('|---|---|---|---|---|---|');
  for (const c of ['MEN', 'VIT', 'ORC', 'WTH', 'CHO', 'DRW']) {
    const h = k => ok.filter(r => secRole(r, c).how === k).length;
    L.push(`| ${c} | ${h('role')} | ${h('fallback')} | ${h('role, no ruin ground in reach')} | ${h('fallback, no ruin ground in reach')} | ${pct(ok.filter(r => secRole(r, c).onRole).length, N)} |`);
  }
  L.push('');
  // ---- ruins ----
  L.push('## The seven authored ruins');
  L.push('');
  L.push('| Ruin | Placed | km from its sector | Facility area: same / neighbour / other | Walk from the Court, h | Not placed: reasons |');
  L.push('|---|---|---|---|---|---|');
  for (const id of ['RUIN-01', 'RUIN-02', 'RUIN-03', 'RUIN-04', 'RUIN-05', 'RUIN-06', 'RUIN-07']) {
    const o = ok.map(r => ruin(r, id)), pl = o.filter(x => x.placed);
    const ar = k => pl.filter(x => (x.role === 'reef' ? x.landingArea : x.area) === k).length;
    const why = new Map(); o.filter(x => !x.placed).forEach(x => { const k = (x.reason || '').replace(/[0-9]+/g, 'n'); why.set(k, (why.get(k) || 0) + 1); });
    L.push(`| ${id} | ${pl.length} of ${N} | ${id === 'RUIN-07' ? 'at the Court' : q(pl.map(x => x.km), f1)} | ${id === 'RUIN-07' ? '–' : `${ar('same')} / ${ar('neighbour')} / ${ar('other')}`} | ${id === 'RUIN-07' ? '–' : q(pl.map(x => x.walk && x.walk.status === 'Ok' ? x.walk.hours : NaN), f1)} | ${[...why].map(([k, v]) => `${v}× ${k}`).join('; ') || '–'} |`);
  }
  L.push('');
  // ---- walks ----
  L.push('## Walking times between the Court and every sector');
  L.push('');
  L.push('On foot today (no road tunnels, no rivers too deep to wade); with transit (lifts, tram, monorail) allowed. Hours, min / median / max.');
  L.push('');
  L.push('| Sector | Walkable | On foot | With transit | Must ford a river |');
  L.push('|---|---|---|---|---|');
  for (const c of ['MEN', 'VIT', 'ORC', 'WTH', 'CHO', 'DRW']) {
    const v = ok.map(r => r.courtWalk[c]).filter(Boolean);
    L.push(`| ${c} | ${v.filter(x => x.status === 'Ok').length} of ${v.length} | ${q(v.map(x => x.status === 'Ok' ? x.hours : NaN), f1)} | ${q(v.map(x => x.transitHours), f1)} | ${v.filter(x => x.mustFord).length} |`);
  }
  const slow = ok.map(r => Math.max(0, ...Object.values(r.courtWalk).filter(v => v.status === 'Ok').map(v => v.hours)));
  L.push('');
  L.push(`Slowest Court–sector walk per seed: ${q(slow, f1)} h. Slowest walk between ADM's key sites (docks, airstrip, comms, Court, watch posts): ${q(ok.map(r => r.s24.slowestKeyH), f1)} h.`);
  L.push('');
  // ---- sites ----
  L.push('## Sites: placement and spacing');
  L.push('');
  L.push('| Kind | Placed per seed | km from the Court | Nearest other site, km | Height, m | Facility area, km² |');
  L.push('|---|---|---|---|---|---|');
  const kinds = [...new Set(ok.flatMap(r => r.sites.map(s => s.kind)))];
  for (const k of kinds) {
    const all = ok.flatMap(r => r.sites.filter(s => s.kind === k)), per = ok.map(r => r.sites.filter(s => s.kind === k).length);
    L.push(`| ${k} | ${q(per, f0)} | ${q(all.map(s => s.fromCourt), f1)} | ${q(all.map(s => s.nearest), f1)} | ${q(all.map(s => s.h), f0)} | ${q(all.map(s => s.areaKm2), f1)} |`);
  }
  L.push('');
  L.push(`Sites per seed ${q(ok.map(r => r.counts.sites), f0)}. Outstations chosen ${q(ok.map(r => r.outstations.chosen), f0)}, placed ${q(ok.map(r => r.outstations.placed), f0)}, on their sector's ground ${pct(ok.reduce((a, r) => a + r.outstations.onRole, 0), ok.reduce((a, r) => a + r.outstations.placed, 0))}.`);
  L.push(`Paddocks: ${q(ok.map(r => r.pads.length), f0)} per seed; ${['apato', 'tyrant', 'ceratopsian', 'crownback', 'hadrosaur'].map(k => `${k} ${q(ok.map(r => (r.pads.find(p => p.key === k) || { km2: NaN }).km2), f1)} km²`).join('; ')}; centre to the Menagerie ${q(ok.flatMap(r => r.pads.map(p => p.fromMen)), f1)} km.`);
  L.push(`Lesser sites: caves ${q(ok.map(r => r.counts.caves), f0)} (lava tubes ${q(ok.map(r => r.counts.tubes), f0)}), wrecks ${q(ok.map(r => r.counts.wrecks), f0)}, generic ruins ${q(ok.map(r => r.counts.ruins), f0)} (ancient satellites ${q(ok.map(r => r.counts.ancient), f0)}).`);
  L.push(`Ley lines: ${q(ok.map(r => r.lines.length), f0)} per seed, survey posts ${q(ok.map(r => r.lines.filter(l => l.survey).length), f0)}. ADM: B1 ${q(ok.map(r => r.adm ? r.adm.b1Depth : NaN), f0)} m below the Court; a river crosses the footprint on ${ok.filter(r => r.adm && r.adm.rivers).length} seeds; service adit found on ${ok.filter(r => r.adm && r.adm.adit).length} seeds, monorail lift on ${ok.filter(r => r.adm && r.adm.lift).length}.`);
  L.push(`Transit: monorail stations ${q(ok.map(r => r.monorail), f0)}, tram stops ${q(ok.map(r => r.tram), f0)}, lifts ${q(ok.map(r => r.lifts), f0)}. Shipwreck beaches walkable from the Court ${q(ok.map(r => r.beaches.ok), f0)} (of ${q(ok.map(r => r.beaches.stretches), f0)} beach stretches of ${BEACH_MIN_CELLS} cells or more).`);
  const st = {}; ok.forEach(r => Object.values(r.states).forEach(v => st[v.state] = (st[v.state] || 0) + 1));
  L.push(`Seeded facility states (data only): ${Object.entries(st).map(([k, v]) => `${k} ${v}`).join(', ')}.`);
  L.push('');
  L.push('## Step-24 measures under program 2');
  L.push('');
  L.push(`Land ${q(ok.map(r => r.s24.landPct), f1)}% of the frame; lowland ${q(ok.map(r => r.s24.lowlandPct), f1)}%; beach ${q(ok.map(r => r.s24.beachPct), f1)}% of the coast; walkable and connected ${q(ok.map(r => r.s24.walkPct), f1)}%; islets ${q(ok.map(r => r.s24.islets), f0)}.`);
  L.push('');
  L.push('## Failing seeds');
  L.push('');
  const bad = ok.filter(r => !r.passed);
  if (!bad.length) L.push('None.');
  bad.forEach(r => L.push(`- ${r.seed}: ${r.checks.filter(c => c.sev === 'Fail').map(c => `${c.key}: ${c.reason}`).join('; ')}`));
  L.push('');
  return L.join('\n');
}
function csv(R) {
  const head = ['seed', 'seconds', 'passed', 'fails', 'warnings', 'court_h', 'court_from_centre_km', 'slowest_court_sector_h', 'outstations', 'paddocks', 'beaches_ok',
    'ruin01', 'ruin02', 'ruin03', 'ruin04', 'ruin05', 'ruin06', 'causeway_m', 'orc_on_role', 'wth_on_role', 'cho_on_role', 'drw_on_role', 'lowland_km2', 'basin_km2', 'ravine_km2', 'error'];
  const rows = [head.join(',')];
  for (const r of R) {
    if (r.error) { rows.push(`${r.seed},${','.repeat(head.length - 3)},${r.error.split('\n')[0].replace(/,/g, ';')}`); continue; }
    const ru = id => { const o = r.ruins.find(x => x.id === id); return o.placed ? (o.walk ? o.walk.status : 'placed') : 'missing'; };
    const r6 = r.ruins.find(x => x.id === 'RUIN-06');
    rows.push([r.seed, r.seconds.toFixed(2), r.passed ? 1 : 0, r.checks.filter(c => c.sev === 'Fail').map(c => c.key).join(' '), r.checks.filter(c => c.sev === 'Warn').map(c => c.key).join(' '),
      r.roles.high.h.toFixed(0), (r.roles.high.fromCentre / 1000).toFixed(2), Math.max(0, ...Object.values(r.courtWalk).filter(v => v.status === 'Ok').map(v => v.hours)).toFixed(2),
      `${r.outstations.placed}/${r.outstations.chosen}`, r.pads.length, r.beaches.ok, ru('RUIN-01'), ru('RUIN-02'), ru('RUIN-03'), ru('RUIN-04'), ru('RUIN-05'), ru('RUIN-06'), r6.placed ? Math.round(r6.causewayM) : '',
      +!!(r.roles['site:ORC'] || {}).onRole, +!!(r.roles['site:WTH'] || {}).onRole, +!!(r.roles['site:CHO'] || {}).onRole, +!!(r.roles['site:DRW'] || {}).onRole,
      r.roles.lowland.km2.toFixed(2), r.roles.basin.km2.toFixed(1), r.roles.ravine.km2.toFixed(1), ''].join(','));
  }
  return rows.join('\n') + '\n';
}
