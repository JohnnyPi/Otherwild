'use strict';
// Seed validation in the lab: a port of BlueHarvest.Sim.World.Generation.IslandStats.Measure,
// IslandWorks.Reachability and IslandChecks (steps 24a–24d), so `island validate` can be run where there
// is no .NET SDK. Reads a world made with generate({ ..., keepInternals: true }) and never changes it.
//   node tools/island-lab/checks.js            self-test: the four test islands against the rows the C# tests pin
// The pinned rows below are copied from IslandStatsTests.cs and IslandReachTests.cs; if they change there,
// copy them here too.
const G = require('./gen.js'), I = G._internal, D = I.D;
const DX = [1, 1, 0, -1, -1, -1, 0, 1], DY = [0, 1, 1, 1, 0, -1, -1, -1], SQ2 = Math.SQRT2, DL = [1, SQ2, 1, SQ2, 1, SQ2, 1, SQ2];

const LOWLAND_BELOW_M = 150, MIN_ISLET_KM2 = 0.1, SLOPE_EDGES = [5, 10, 20, 30, 38];
const WADE_DEPTH_DM = 12; // WaterLevels.WadeDepthDm
const deepAtBaseFlow = q => Math.max(0.3, 0.3 * D.pow(q, 0.4)) * 10 > WADE_DEPTH_DM;
const slopeBin = deg => { let k = 0; while (k < SLOPE_EDGES.length && deg >= SLOPE_EDGES[k]) k++; return k; };
const ANCHOR_KINDS = G.ANCHOR_KINDS2; // docks, airstrip, comms, the Court (in place of the control centre), watch posts

function grid(w) {
  if (!w._grid) throw new Error('generate the world with keepInternals: true');
  return w._grid;
}
function besideSea(land, nx, ny, i) {
  const x = i % nx, y = (i - x) / nx;
  for (let k = 0; k < 8; k++) { const xx = x + DX[k], yy = y + DY[k]; if (xx < 0 || yy < 0 || xx >= nx || yy >= ny || !land[yy * nx + xx]) return true; }
  return false;
}
function drainsToSea(T, land, nx, ny, start) {
  let i = start;
  for (let steps = 0; steps < T.n; steps++) {
    const r = T.rec[i];
    if (r === -1) return T.mouth[i] >= 0 || besideSea(land, nx, ny, i);
    if (r < 0) return false;
    i = r;
  }
  return false;
}
// the facility table the stats count against: the program's (program 2 brings its own)
function facilityTable(w) { return w.works.facilityTable || G.FAC; }
function paddocksWanted(w) { return w.params.paddockSize > 0 ? (w.works.paddocksWanted || G.PADDOCKS.length) : 0; }

/** IslandStats.Measure */
function measure(w) {
  const g = grid(w), nx = w.nx, ny = w.ny, n = nx * ny, cell = w.cell, cellKm2 = cell * cell / 1e6, land = w.land, W = w.works, WG = W.walkGrid;
  const label = new Int32Array(n), pieces = I.components(land, nx, ny, label);
  let main = -1; for (let k = 0; k < pieces.length; k++) if (main < 0 || pieces[k] > pieces[main]) main = k;
  const others = []; for (let k = 0; k < pieces.length; k++) if (k !== main) others.push(pieces[k] * cellKm2);
  others.sort((a, b) => b - a);
  const wn = WG.cnx * WG.cny, walkMask = new Uint8Array(wn); for (let k = 0; k < wn; k++) walkMask[k] = WG.pass[k] ? 1 : 0;
  const walkLabel = new Int32Array(wn), patches = I.components(walkMask, WG.cnx, WG.cny, walkLabel);
  let walkMain = -1; for (let k = 0; k < patches.length; k++) if (walkMain < 0 || patches[k] > patches[walkMain]) walkMain = k;
  const walkCellAt = (x, y) => I.clamp(Math.floor(y / WG.cs), 0, WG.cny - 1) * WG.cnx + I.clamp(Math.floor(x / WG.cs), 0, WG.cnx - 1);
  let landCells = 0, dryCells = 0, lowland = 0, walkable = 0, walkConnected = 0, coast = 0, beach = 0, rocky = 0, cliff = 0, mainCoast = 0, mainBeach = 0;
  let pits = 0, coastalPits = 0, deep = 0, highest = 0, largestQ = 0;
  const slopes = new Array(SLOPE_EDGES.length + 1).fill(0), T = g.T;
  for (let i = 0; i < n; i++) {
    if (!land[i]) continue;
    landCells++;
    const onMain = label[i] === main, cc = g.coast[i];
    if (cc !== 0) { coast++; if (onMain) mainCoast++; if (cc === 1) { beach++; if (onMain) mainBeach++; } else if (cc === 2) rocky++; else if (cc === 3) cliff++; }
    if (T.rec[i] === -1 && T.mouth[i] < 0) { pits++; if (besideSea(land, nx, ny, i)) coastalPits++; }
    if (g.isRiver[i]) { const q = g.Q[i]; if (q > largestQ) largestQ = q; if (deepAtBaseFlow(q)) deep++; }
    if (!isNaN(g.lake[i])) continue;
    dryCells++;
    const h = g.H[i]; if (h > highest) highest = h; if (h < LOWLAND_BELOW_M) lowland++;
    slopes[slopeBin(g.slopeD[i])]++;
    const wc = walkCellAt((i % nx + 0.5) * cell, (Math.floor(i / nx) + 0.5) * cell);
    if (WG.pass[wc]) { walkable++; if (walkLabel[wc] === walkMain) walkConnected++; }
  }
  let toSea = 0; for (const r of w.rivers) if (drainsToSea(T, land, nx, ny, r.head)) toSea++;
  const facilities = facilityTable(w).map(F => ({ key: F.key, name: F.name, major: !!F.major, wanted: F.count, placed: W.sites.filter(t => t.kind === F.key).length }));
  facilities.forEach(f => { f.short = Math.max(0, f.wanted - f.placed); });
  const S = {
    seed: w.params.seed, scale: w.params.scale, cells: n, cellKm2, landCells, dryCells, mainKm2: main < 0 ? 0 : pieces[main] * cellKm2, otherLandKm2: others,
    rivers: w.rivers.length, riversToSea: toSea, largestRiverQ: largestQ, deepRiverCells: deep, lakes: w.lakes.length, lakeKm2: w.lakes.reduce((a, l) => a + l.area, 0),
    pitCells: pits, coastalPitCells: coastalPits, slopeCells: slopes, highestM: highest, lowlandCells: lowland, walkableCells: walkable, walkableConnectedCells: walkConnected,
    coastCells: coast, beachCells: beach, rockyCells: rocky, cliffCells: cliff, mainCoastCells: mainCoast, mainBeachCells: mainBeach,
    facilities, paddocksWanted: paddocksWanted(w), paddocksPlaced: W.paddocks.length, roadKm: W.roadKm, mainRoadKm: W.mainKm, bridges: W.bridges, tunnels: W.tunnels
  };
  S.landFraction = S.landCells / S.cells; S.landKm2 = S.landCells * cellKm2; S.islets = others.filter(a => a >= MIN_ISLET_KM2).length; S.largestIsletKm2 = others.length ? others[0] : 0;
  S.riversToSeaShare = S.rivers ? S.riversToSea / S.rivers : 0; S.inlandPitCells = S.pitCells - S.coastalPitCells;
  S.lowlandShare = dryCells ? lowland / dryCells : 0; S.walkableShare = dryCells ? walkable / dryCells : 0; S.walkableConnectedShare = dryCells ? walkConnected / dryCells : 0;
  S.steepShare = dryCells ? (slopes[slopes.length - 1] + slopes[slopes.length - 2]) / dryCells : 0;
  S.beachShare = mainCoast ? mainBeach / mainCoast : 0; S.beachShareAll = coast ? beach / coast : 0;
  S.facilitiesShort = facilities.reduce((a, f) => a + f.short, 0); S.paddocksShort = Math.max(0, S.paddocksWanted - S.paddocksPlaced);
  return S;
}

/**
 * IslandWorks.TravelCore: minutes between the listed walking-grid cells (walk[a][b] from tcells[a] to tcells[b]) with some
 * cells shut. sources limits which rows are walked (all of them by default); the others stay infinite.
 */
function travelCore(w, tcells, blocked, sources) {
  const WG = w.works.walkGrid, { cnx, cny, cs, ch, pass, spd, wade, onRoad } = WG, cn = cnx * cny, targets = tcells, sites = tcells.map((_, k) => k);
  const tob = sl => 6 * D.exp(-3.5 * Math.abs(sl + 0.05)) / 3.6 / (6 * D.exp(-3.5 * 0.05) / 3.6) * 1.4;
  const cuts = (x, y, xx, yy) => { const a = y * cnx + xx, b = yy * cnx + x, sA = blocked[a] !== 0, sB = blocked[b] !== 0; return (sA || sB) && (sA || !pass[a]) && (sB || !pass[b]); };
  const ns = sites.length, walk = sites.map(() => new Array(ns).fill(Infinity));
  const wd = new Float64Array(cn), wdone = new Uint8Array(cn), wh = new I.Heap(cn * 8);
  for (let a = 0; a < ns; a++) {
    if (sources && !sources.includes(a)) continue;
    wd.fill(Infinity); wdone.fill(0); wh.n = 0;
    const s0 = targets[sites[a]];
    if (!pass[s0] || (blocked && blocked[s0])) continue;
    wd[s0] = 0; wh.push(0, s0); let left = ns;
    while (wh.n > 0 && left > 0) {
      const c = wh.pop(); if (wdone[c]) continue; wdone[c] = 1;
      for (let b = 0; b < ns; b++) if (targets[sites[b]] === c && walk[a][b] === Infinity) { walk[a][b] = wd[c] / 60; left--; }
      const x = c % cnx, y = (c - x) / cnx;
      for (let k = 0; k < 8; k++) {
        const xx = x + DX[k], yy = y + DY[k]; if (xx < 0 || yy < 0 || xx >= cnx || yy >= cny) continue;
        const j = yy * cnx + xx; if (!pass[j] || wdone[j]) continue;
        if (blocked && (blocked[j] || (k % 2 === 1 && cuts(x, y, xx, yy)))) continue;
        const d = DL[k] * cs, sl = (ch[j] - ch[c]) / d, roads = onRoad[c] && onRoad[j];
        if (Math.abs(sl) > 0.8 && !roads) continue;
        const v = tob(roads ? sl * 0.6 : sl) * (spd[c] + spd[j]) / 2, nd = wd[c] + d / Math.max(0.05, v) + wade[j];
        if (nd < wd[j]) { wd[j] = nd; wh.push(nd, j); }
      }
    }
  }
  return walk;
}

/**
 * IslandWorks.Reachability: walking routes between every pair of sites of these kinds (or the listed site
 * indices), each also timed with road tunnels shut, deep rivers shut, and every river shut.
 */
// what shuts each walking-grid cell: road tunnels, rivers too deep to wade at base flow, and every river over 1 m³/s
function shutMasks(w) {
  const W = w.works, WG = W.walkGrid, g = grid(w), nx = w.nx, ny = w.ny, cell = w.cell, cn = WG.cnx * WG.cny;
  const f = Math.max(1, D.round(256 / cell)), tunnel = new Uint8Array(cn), deep = new Uint8Array(cn), river = new Uint8Array(cn);
  const dry = i => w.land[i] && isNaN(g.lake[i]);
  for (let c = 0; c < cn; c++) {
    if (!WG.pass[c]) continue;
    const cx = c % WG.cnx, cy = (c - cx) / WG.cnx; let lc = 0, cliffy = 0, tot = 0, rq = 0, surfaceRoad = false;
    for (let y = cy * f; y < Math.min(ny, cy * f + f); y++) for (let x = cx * f; x < Math.min(nx, cx * f + f); x++) {
      const i = y * nx + x; tot++;
      if (W.roadCell[i] && !W.tunnelCell[i]) surfaceRoad = true;
      if (!dry(i)) continue;
      lc++; if (g.isRiver[i] && g.Q[i] > 1) rq = Math.max(rq, g.Q[i]); if (g.slopeD[i] > 38) cliffy++;
    }
    if (!surfaceRoad && (lc * 2 < tot || cliffy * 2 > lc)) tunnel[c] = 1;
    if (!surfaceRoad && rq > 0) { river[c] = 1; if (deepAtBaseFlow(rq)) deep[c] = 1; }
  }
  return { tunnel, deep, river };
}
// the five timings Reachability compares, between walking-grid cells (a listed cell is never shut)
function timings(w, tcells, sources) {
  const WG = w.works.walkGrid, cn = WG.cnx * WG.cny, { tunnel, deep, river } = shutMasks(w);
  const shut = (...masks) => { const m = new Uint8Array(cn); for (let c = 0; c < cn; c++) for (const k of masks) if (k[c]) m[c] = 1; for (const t of tcells) m[t] = 0; return m; };
  return { any: travelCore(w, tcells, null, sources), noTunnel: travelCore(w, tcells, shut(tunnel), sources), noDeep: travelCore(w, tcells, shut(deep), sources),
    neither: travelCore(w, tcells, shut(tunnel, deep), sources), dry: travelCore(w, tcells, shut(tunnel, river), sources) };
}
function routeStatus(WG, T, a, b, ta, tb) {
  if (T.any[a][b] === Infinity) return !WG.pass[ta] || !WG.pass[tb] ? 'NoGround' : 'NoRoute';
  if (T.neither[a][b] !== Infinity) return 'Ok';
  if (T.noTunnel[a][b] !== Infinity) return 'NeedsDeepWater';
  if (T.noDeep[a][b] !== Infinity) return 'NeedsTunnel';
  return 'NeedsBoth';
}
/** The walking-grid cell a point is walked from: its own, or the nearest passable one within 5 cells (as the lab's site targets). */
function targetCell(w, x, y) {
  const WG = w.works.walkGrid, cnx = WG.cnx, cny = WG.cny;
  const c0 = I.clamp(Math.floor(y / WG.cs), 0, cny - 1) * cnx + I.clamp(Math.floor(x / WG.cs), 0, cnx - 1); if (WG.pass[c0]) return c0;
  const x0 = c0 % cnx, y0 = (c0 - x0) / cnx;
  for (let rr = 1; rr < 6; rr++) for (let yy = y0 - rr; yy <= y0 + rr; yy++) for (let xx = x0 - rr; xx <= x0 + rr; xx++)
    if (xx >= 0 && yy >= 0 && xx < cnx && yy < cny && WG.pass[yy * cnx + xx]) return yy * cnx + xx;
  return c0;
}
/** Routes from the first point to each of the others: [{ status, minutes, minutesAnyWay, mustFord }], one per other point. */
function reachFrom(w, points) {
  const WG = w.works.walkGrid, tc = points.map(([x, y]) => targetCell(w, x, y)), T = timings(w, tc, [0]);
  return tc.slice(1).map((t, k) => { const b = k + 1, status = routeStatus(WG, T, 0, b, tc[0], t);
    return { status, minutes: status === 'Ok' ? T.neither[0][b] : Infinity, minutesAnyWay: T.any[0][b], mustFord: status === 'Ok' && T.dry[0][b] === Infinity }; });
}
function reach(w, kindsOrSites) {
  const W = w.works, WG = W.walkGrid;
  const sites = typeof kindsOrSites[0] === 'number' ? kindsOrSites.slice() : W.sites.map((t, a) => kindsOrSites.includes(t.kind) ? a : -1).filter(a => a >= 0);
  const tc = sites.map(s => WG.targets[s]), Tm = timings(w, tc);
  const any = Tm.any, noTunnel = Tm.noTunnel, noDeep = Tm.noDeep, neither = Tm.neither, dryW = Tm.dry;
  const routes = [];
  for (let a = 0; a < sites.length; a++) for (let b = a + 1; b < sites.length; b++) {
    let status;
    if (any[a][b] === Infinity) status = !WG.pass[WG.targets[sites[a]]] || !WG.pass[WG.targets[sites[b]]] ? 'NoGround' : 'NoRoute';
    else if (neither[a][b] !== Infinity) status = 'Ok';
    else if (noTunnel[a][b] !== Infinity) status = 'NeedsDeepWater';
    else if (noDeep[a][b] !== Infinity) status = 'NeedsTunnel';
    else status = 'NeedsBoth';
    const ok = status === 'Ok', mustFord = ok && dryW[a][b] === Infinity;
    routes.push({ fromSite: sites[a], toSite: sites[b], from: W.sites[sites[a]].name, to: W.sites[sites[b]].name, status,
      minutes: ok ? neither[a][b] : Infinity, minutesAnyWay: any[a][b], mustFord, dryMinutes: ok && !mustFord ? dryW[a][b] : Infinity });
  }
  const R = { anchorSites: sites, anchors: sites.map(s => W.sites[s].name), routes };
  R.gaps = routes.filter(r => r.status !== 'Ok').length;
  R.tunnelGaps = routes.filter(r => r.status === 'NeedsTunnel' || r.status === 'NeedsBoth').length;
  R.deepGaps = routes.filter(r => r.status === 'NeedsDeepWater' || r.status === 'NeedsBoth').length;
  R.groundGaps = routes.filter(r => r.status === 'NoGround' || r.status === 'NoRoute').length;
  R.mustFord = routes.filter(r => r.mustFord).length; R.fullyConnected = R.gaps === 0;
  R.slowestMinutes = routes.filter(r => r.status === 'Ok').reduce((m, r) => Math.max(m, r.minutes), 0);
  const det = routes.filter(r => r.status === 'Ok' && !r.mustFord && r.minutes > 0).map(r => r.dryMinutes / r.minutes);
  R.worstDryDetour = det.length ? Math.max(...det) : 1;
  return R;
}

// ---------- SiteProgramMeasures (P4e): what the Crosswake Island checks read ----------
const SECTOR_SITE = { MEN: 'genetics', VIT: 'orgone', ORC: 'orchard', WTH: 'weather', CHO: 'choir', DRW: 'drowned' };
// thresholds of the program checks (SiteProgramMeasures / IslandChecks in C#)
const P4E = {
  travelWarnH: 20,     // slowest Court–sector walk on foot, hours (Warn)
  beachMinCells: 4,    // a shipwreck beach: a stretch of beach coast at least this many island cells long…
  beachClearM: 2000,   // …at least this far from every site, and walkable from the Court
  startSitesMin: 3
};
/**
 * SiteProgramMeasures.Measure: walks from the Court to every sector, every authored ruin's perimeter (RUIN-06's landing on
 * the shore) and every shipwreck beach, in one ReachFrom; which facility area each ruin lies in; the paddocks, the pen,
 * the outstations, the lines, ADM's footprint and the site program's placement failures.
 */
function programMeasures(w) {
  const W = w.works, P = W.program2, sites = W.sites, nx = w.nx, ny = w.ny, cell = w.cell, area = cell * cell / 1e6;
  const court = sites.find(t => t.kind === 'court');
  const secSite = code => sites.find(t => t.kind === SECTOR_SITE[code]);
  const missing = Object.keys(SECTOR_SITE).filter(c => !secSite(c)).concat(court ? [] : ['Court']);
  // beaches: stretches of beach coast on the main island, each walked to from the cell nearest its mean
  const land = w.land, coast = grid(w).coast, lbl = new Int32Array(nx * ny), sizes = I.components(land, nx, ny, lbl);
  let main = 0; sizes.forEach((v, k) => { if (v > sizes[main]) main = k; });
  const bm = new Uint8Array(nx * ny); for (let i = 0; i < nx * ny; i++) if (coast[i] === 1 && lbl[i] === main) bm[i] = 1;
  const bl = new Int32Array(nx * ny), bsz = I.components(bm, nx, ny, bl), stretches = [];
  for (let k = 0; k < bsz.length; k++) {
    if (bsz[k] < P4E.beachMinCells) continue;
    let sx = 0, sy = 0; const cells = []; for (let i = 0; i < nx * ny; i++) if (bl[i] === k) { cells.push(i); sx += (i % nx + 0.5) * cell; sy += (Math.floor(i / nx) + 0.5) * cell; }
    const mx = sx / cells.length, my = sy / cells.length; let bi = cells[0], bd = 1e30;
    for (const i of cells) { const d = D.hyp((i % nx + 0.5) * cell - mx, (Math.floor(i / nx) + 0.5) * cell - my); if (d < bd) { bd = d; bi = i; } }
    const x = (bi % nx + 0.5) * cell, y = (Math.floor(bi / nx) + 0.5) * cell, clear = sites.every(t => D.hyp(t.x - x, t.y - y) >= P4E.beachClearM);
    stretches.push({ x, y, cells: bsz[k], km: bsz[k] * cell / 1000, clear, status: null });
  }
  // the walks: the Court first, then the sectors, the ruins and the clear beaches, in that order
  const courtWalk = {}, ruinWalk = {};
  if (court) {
    const pts = [[court.x, court.y]], what = [];
    for (const c of Object.keys(SECTOR_SITE)) { const t = secSite(c); if (t) { pts.push([t.x, t.y]); what.push({ type: 'sector', code: c, site: t.id }); } }
    for (const q of P.ruins) if (q.placed && q.id !== 'RUIN-07') { pts.push(q.landing || [q.x, q.y]); what.push({ type: 'ruin', id: q.id }); }
    for (const b of stretches) if (b.clear) { pts.push([b.x, b.y]); what.push({ type: 'beach', b }); }
    reachFrom(w, pts).forEach((r, k) => {
      const it = what[k];
      if (it.type === 'sector') courtWalk[it.code] = { status: r.status, minutes: r.minutes, hours: r.minutes / 60, anyHours: r.minutesAnyWay / 60, transitHours: W.walkTransit[court.id][it.site] / 60, mustFord: r.mustFord };
      else if (it.type === 'ruin') ruinWalk[it.id] = { status: r.status, minutes: r.minutes, hours: r.minutes / 60 };
      else it.b.status = r.status;
    });
  }
  const beachesOk = stretches.filter(b => b.status === 'Ok').length;
  // facility areas: sizes, neighbours, and whether each ruin is in its sector's area or a neighbour of it
  const FA = G.facilityAreas(w), areaKm2 = new Float64Array(sites.length), nb = sites.map(() => new Set());
  for (let i = 0; i < nx * ny; i++) {
    const a = FA.area[i]; if (a < 0) continue; areaKm2[a] += area;
    const x = i % nx; if (x + 1 < nx) { const b = FA.area[i + 1]; if (b >= 0 && b !== a) { nb[a].add(b); nb[b].add(a); } }
    if (i + nx < nx * ny) { const b = FA.area[i + nx]; if (b >= 0 && b !== a) { nb[a].add(b); nb[b].add(a); } }
  }
  const ruins = P.ruins.map(q => {
    const o = { id: q.id, role: q.role, placed: q.placed, reason: q.reason || null, inBand: q.inBand || 0, km: q.fromSector ? q.fromSector / 1000 : 0 };
    if (q.placed && q.id !== 'RUIN-07') {
      const a = FA.area[q.cell], home = q.sectorSite; o.area = a === home ? 'same' : a >= 0 && nb[home].has(a) ? 'neighbour' : a < 0 ? 'none (offshore)' : 'other';
      if (q.role === 'reef') { const la = FA.area[Math.min(ny - 1, Math.floor(q.landing[1] / cell)) * nx + Math.min(nx - 1, Math.floor(q.landing[0] / cell))]; o.landingArea = la === home ? 'same' : la >= 0 && nb[home].has(la) ? 'neighbour' : 'other'; o.approach = q.approach; o.causewayM = q.causewayM; }
      o.walk = ruinWalk[q.id] || null;
    }
    return o;
  });
  const perSector = {}; P.outstations.forEach(o => perSector[o.sector] = (perSector[o.sector] || 0) + 1);
  return {
    court: court ? court.id : -1, missing, courtWalk, ruins, stretches, beachesOk, areaKm2,
    pen: sites.some(t => t.kind === 'raptors'),
    outstations: P.outstations.length, outstationsWanted: P.outstationCount, outstationsMaxPerSector: Math.max(0, ...Object.values(perSector)), perSector,
    lines: P.lines.length, surveys: P.lines.filter(l => l.survey != null).length,
    adm: P.adm ? { wetCells: P.adm.wetCells, under: P.adm.under.slice() } : null,
    placement: P.failures.filter(f => !f.key.startsWith('ruin:')).map(f => `${f.key}: ${f.reason}`)
  };
}
const SECTORS = Object.keys(SECTOR_SITE);
const courtWalks = M => SECTORS.filter(c => M.courtWalk[c]).map(c => M.courtWalk[c]);
const slowestCourtMinutes = M => courtWalks(M).filter(v => v.status === 'Ok').reduce((m, v) => Math.max(m, v.minutes), 0);
const ruinsOutOfArea = M => M.ruins.filter(o => o.area && (o.role === 'reef' ? o.landingArea : o.area) === 'other').map(o => o.id);
const ruinsNotWalkable = M => M.ruins.filter(o => !o.placed || (o.walk && o.walk.status !== 'Ok')).map(o => o.placed ? `${o.id} ${o.walk.status}` : `${o.id} (${o.reason})`);
// SiteProgramMeasures' CSV part (IslandReport.ProgramRow)
const PROGRAM_KEYS = ['sectors_missing', 'court_routes_ok', 'slowest_court_minutes', 'ruins_walkable', 'ruins_out_of_area', 'beach_stretches', 'clear_beaches', 'start_sites',
  'raptor_pen', 'outstations', 'outstations_wanted', 'ley_lines', 'survey_posts', 'adm_wet_cells', 'adm_under', 'placement_failures'];
const programRow = M => [M.missing.length, courtWalks(M).filter(v => v.status === 'Ok').length].map(String).concat([fmt(slowestCourtMinutes(M), 6)],
  [M.ruins.filter(o => o.walk && o.walk.status === 'Ok').length, ruinsOutOfArea(M).length, M.stretches.length, M.stretches.filter(b => b.clear).length, M.beachesOk,
    M.pen ? 1 : 0, M.outstations, M.outstationsWanted, M.lines, M.surveys, M.adm ? M.adm.wetCells : -1, M.adm ? M.adm.under.length : -1, M.placement.length].map(String));
/** The detailed pin for one island: every walk and every ruin (SiteProgramMeasures.Describe). */
function programPin(M) {
  const walk = v => `${v.status}:${Number.isFinite(v.minutes) ? fmt(v.minutes, 6) : 'inf'}`;
  return [
    'missing=' + M.missing.join('+'),
    'court=' + SECTORS.filter(c => M.courtWalk[c]).map(c => `${c}:${walk(M.courtWalk[c])}${M.courtWalk[c].mustFord ? ':ford' : ''}`).join('+'),
    'ruins=' + M.ruins.map(o => o.placed ? `${o.id}:${o.area || '-'}${o.landingArea ? '/' + o.landingArea : ''}${o.walk ? ':' + walk(o.walk) : ''}` : `${o.id}:missing`).join('+'),
    'beaches=' + M.stretches.map(b => `${b.cells}${b.clear ? ':' + (b.status || '-') : ''}`).join('+'),
    `pen=${M.pen ? 1 : 0}`, `outstations=${M.outstations}/${M.outstationsWanted}/${M.outstationsMaxPerSector}`, `lines=${M.lines}/${M.surveys}`,
    'adm=' + (M.adm ? `${M.adm.wetCells}/${M.adm.under.join('+')}` : 'none'), `placement=${M.placement.length}`
  ].join(' ');
}

// ---------- IslandChecks ----------
const T24 ={ landMin: 0.22, landMax: 0.42, lowlandMin: 0.30, beachMin: 0.15, walkConnMin: 0.93, isletsMin: 3, isletsMax: 8 };
const P = v => fmt(100 * v, 1) + '%';
function missing(S, major) {
  const shortOf = S.facilities.filter(f => f.short > 0 && (major ? f.major || f.placed === 0 : !f.major && f.placed > 0));
  return shortOf.length ? shortOf.map(f => `${f.name} ${f.placed} of ${f.wanted}`).join(', ') + ' placed' : null;
}
function routesReason(R) {
  if (R.fullyConnected) return null;
  const parts = [];
  if (R.tunnelGaps) parts.push(`${R.tunnelGaps} need a tunnel`); if (R.deepGaps) parts.push(`${R.deepGaps} cross deep water`); if (R.groundGaps) parts.push(`${R.groundGaps} have no ground or no route`);
  return `${R.gaps} of ${R.routes.length} key-site pairs can't be walked (${parts.join(', ')})`;
}
const CHECKS = [
  ['land', 'Fail', c => c.S.landFraction < T24.landMin || c.S.landFraction > T24.landMax ? `land ${P(c.S.landFraction)} of the frame, need ${P(T24.landMin)}–${P(T24.landMax)}` : null],
  ['lowland', 'Fail', c => c.S.lowlandShare < T24.lowlandMin ? `lowland ${P(c.S.lowlandShare)} of dry land, need ${P(T24.lowlandMin)}` : null],
  ['beach', 'Fail', c => c.S.beachShare < T24.beachMin ? `beach ${P(c.S.beachShare)} of the coast, need ${P(T24.beachMin)}` : null],
  ['walkable', 'Fail', c => c.S.walkableConnectedShare < T24.walkConnMin ? `walkable ground ${P(c.S.walkableConnectedShare)} of dry land, need ${P(T24.walkConnMin)}` : null],
  ['facilities', 'Fail', c => missing(c.S, true)],
  ['facilities-minor', 'Warn', c => missing(c.S, false)],
  ['paddocks', 'Fail', c => c.S.paddocksShort > 0 || (c.M && !c.M.pen) ? `${c.S.paddocksPlaced} of ${c.S.paddocksWanted} paddocks placed${c.M && !c.M.pen ? ', no raptor pen' : ''}` : null],
  ['anchors', 'Fail', c => routesReason(c.R)],
  ['rivers', 'Warn', c => c.S.riversToSea < c.S.rivers || c.S.inlandPitCells > 0 ? `${c.S.rivers - c.S.riversToSea} rivers don't reach the sea, ${c.S.inlandPitCells} inland pit cells` : null],
  ['islets', 'Warn', c => c.S.islets < T24.isletsMin || c.S.islets > T24.isletsMax ? `${c.S.islets} islets, the design asks for ${T24.isletsMin}–${T24.isletsMax}` : null],
  // the site program's checks (P4e); they pass when there are no program measures (ctx.M)
  ['sectors', 'Fail', c => c.M && c.M.missing.length ? 'missing: ' + c.M.missing.join(', ') : null],
  ['court-routes', 'Fail', c => { if (!c.M) return null; const bad = SECTORS.filter(k => c.M.courtWalk[k] && c.M.courtWalk[k].status !== 'Ok').map(k => `${k} ${c.M.courtWalk[k].status}`); return bad.length ? 'Court to ' + bad.join(', ') : null; }],
  ['travel', 'Warn', c => { if (!c.M) return null; const h = slowestCourtMinutes(c.M) / 60; return h > P4E.travelWarnH ? `slowest Court–sector walk ${h.toFixed(1)} h, over ${P4E.travelWarnH} h` : null; }],
  ['start-sites', 'Fail', c => c.M && c.M.beachesOk < P4E.startSitesMin ? `${c.M.beachesOk} shipwreck beaches, need ${P4E.startSitesMin}` : null],
  ['ruins', 'Fail', c => { if (!c.M) return null; const bad = ruinsNotWalkable(c.M); return bad.length ? bad.join('; ') : null; }],
  ['ruin-areas', 'Fail', c => { if (!c.M) return null; const far = ruinsOutOfArea(c.M); return far.length ? far.join(', ') + " outside its sector's facility area and its neighbours" : null; }],
  ['outstations', 'Fail', c => c.M && (c.M.outstations !== c.M.outstationsWanted || c.M.outstationsMaxPerSector > 2) ? `${c.M.outstations} of ${c.M.outstationsWanted} placed, at most ${c.M.outstationsMaxPerSector} in a sector` : null],
  ['ley', 'Fail', c => c.M && c.M.lines < 4 ? `${c.M.lines} of 4 lines` : null],
  ['survey', 'Warn', c => c.M && c.M.surveys < 4 ? `${c.M.surveys} of 4 survey posts` : null],
  ['adm', 'Fail', c => !c.M ? null : !c.M.adm ? 'no footprint' : c.M.adm.wetCells || c.M.adm.under.length ? `footprint under ${c.M.adm.wetCells} samples of sea or lake, and under ${c.M.adm.under.join(', ') || 'no other compound'}` : null],
  ['placement', 'Fail', c => c.M && c.M.placement.length ? c.M.placement.join('; ') : null]
];
/** IslandChecks.Run, plus any extra checks ([key, 'Fail' | 'Warn', ctx => reason | null]). */
function validate(ctx, extra) {
  const failures = [], warnings = [];
  for (const [key, sev, test] of CHECKS.concat(extra || [])) { const reason = test(ctx); if (reason == null) continue; (sev === 'Fail' ? failures : warnings).push({ key, reason }); }
  return { failures, warnings, passed: failures.length === 0 };
}

// ---------- rows, formatted as IslandReport.StatsRow / ReachRow ----------
// .NET formats a double for a custom format string from 15 significant digits, then rounds half away from zero.
function fmt(v, decimals) {
  if (v === Infinity) return '∞'; if (v === -Infinity) return '-∞'; if (Number.isNaN(v)) return 'NaN';
  if (v === 0) return '0';
  const neg = v < 0, e = Number(Math.abs(v).toPrecision(15)).toString();
  let [ip, fp = ''] = (e.includes('e') ? Math.abs(Number(e)).toFixed(20) : e).split('.');
  if (fp.length > decimals) {
    const up = fp.charCodeAt(decimals) >= 53; fp = fp.slice(0, decimals);
    if (up) { let digits = (ip + fp).split('').map(Number), k = digits.length - 1; while (k >= 0) { if (digits[k] < 9) { digits[k]++; break; } digits[k] = 0; k--; } if (k < 0) digits.unshift(1); const s = digits.join(''); ip = s.slice(0, s.length - fp.length); fp = s.slice(s.length - fp.length); }
  }
  fp = fp.replace(/0+$/, '');
  const out = fp ? ip + '.' + fp : ip;
  return neg && out !== '0' ? '-' + out : out;
}
const f6 = v => fmt(v, 6);
const STATS_COLS = [
  ['land_pct', s => 100 * s.landFraction], ['land_km2', s => s.landKm2], ['main_km2', s => s.mainKm2], ['islets', s => s.islets], ['largest_islet_km2', s => s.largestIsletKm2],
  ['rivers', s => s.rivers], ['rivers_to_sea_pct', s => 100 * s.riversToSeaShare], ['largest_river_q', s => s.largestRiverQ], ['deep_river_cells', s => s.deepRiverCells],
  ['lakes', s => s.lakes], ['lake_km2', s => s.lakeKm2], ['pit_cells', s => s.pitCells], ['highest_m', s => s.highestM], ['lowland_pct', s => 100 * s.lowlandShare],
  ['steep_pct', s => 100 * s.steepShare], ['walkable_pct', s => 100 * s.walkableShare], ['walkable_connected_pct', s => 100 * s.walkableConnectedShare],
  ['beach_pct', s => 100 * s.beachShare], ['beach_all_pct', s => 100 * s.beachShareAll], ['facilities_short', s => s.facilitiesShort], ['paddocks_placed', s => s.paddocksPlaced],
  ['road_km', s => s.roadKm], ['bridges', s => s.bridges], ['tunnels', s => s.tunnels], ['coastal_pit_cells', s => s.coastalPitCells], ['inland_pit_cells', s => s.inlandPitCells]
];
function statsRow(S) {
  const keys = STATS_COLS.map(c => c[0]), vals = STATS_COLS.map(c => f6(c[1](S)));
  S.slopeCells.forEach((v, b) => { keys.push(`slope_bin${b}_cells`); vals.push(String(v)); });
  S.facilities.forEach(f => { keys.push(`placed_${f.key}`); vals.push(String(f.placed)); });
  return { keys, vals, get(k) { return vals[keys.indexOf(k)]; } };
}
const REACH_KEYS = ['anchors', 'anchor_pairs', 'anchor_gaps', 'tunnel_gaps', 'deep_gaps', 'no_ground_gaps', 'must_ford_pairs', 'slowest_anchor_minutes', 'worst_dry_detour'];
const reachRow = R => [R.anchors.length, R.routes.length, R.gaps, R.tunnelGaps, R.deepGaps, R.groundGaps, R.mustFord].map(String).concat([f6(R.slowestMinutes), f6(R.worstDryDetour)]);

module.exports = { measure, reach, reachFrom, targetCell, validate, travelCore, statsRow, reachRow, REACH_KEYS, ANCHOR_KINDS, CHECKS, T24, fmt, deepAtBaseFlow,
  programMeasures, programRow, programPin, PROGRAM_KEYS, P4E, SECTOR_SITE, slowestCourtMinutes };

// ---------- self-test against the C# pins ----------
if (require.main === module) {
  const CASES = { Default: {}, Seed12: { seed: 12, scale: 75 }, SmallNoCliffs: { seed: 44, scale: 50, wind: 100, cliffs: 0, iterations: 5, pali: 0.5 }, CoolWet: { seed: 9, scale: 60, seaTemp: 21, cloudBase: 500, wetlands: 1.5, rain: 1.3 } };
  const STATS_PINNED_COLS = 'land_pct,land_km2,main_km2,islets,largest_islet_km2,rivers,rivers_to_sea_pct,largest_river_q,deep_river_cells,lakes,lake_km2,pit_cells,highest_m,lowland_pct,steep_pct,walkable_pct,walkable_connected_pct,beach_pct,beach_all_pct,facilities_short,paddocks_placed,road_km,bridges,tunnels,slope_bin0_cells,slope_bin1_cells,slope_bin2_cells,slope_bin3_cells,slope_bin4_cells,slope_bin5_cells,placed_court,placed_docks,placed_airstrip,placed_comms,placed_genetics,placed_raptors,placed_orgone,placed_orchard,placed_weather,placed_choir,placed_drowned,placed_geothermal,placed_depot,placed_watch,placed_yard,placed_survey,placed_outstation,coastal_pit_cells,inland_pit_cells'.split(',');
  const STATS_PINNED = { // IslandStatsTests.Pinned
    Default: '31.52579,1679.966208,1671.839744,3,5.111808,150,100,6.06677,0,1,0.294912,0,1162.126102,42.403847,2.467835,98.387616,97.924287,34.134078,33.907147,0,5,189.765291,2,1,56315,29163,13298,1213,913,1617,1,2,1,1,1,1,1,1,1,1,1,1,2,3,1,4,2,0,0',
    Seed12: '28.518409,854.8352,852.819968,2,1.622016,102,100,2.017199,0,1,0.57344,0,1191.598906,37.491369,3.716916,97.543153,97.332183,24.569241,25.077208,0,5,157.355163,4,5,17099,20318,11461,1324,683,1255,1,2,1,1,1,1,1,1,1,1,1,1,2,3,1,4,5,0,0',
    SmallNoCliffs: '30.999115,412.975104,409.321472,3,1.916928,44,100,1.882016,0,2,0.57344,1,1153.002823,36.800286,1.557348,99.555044,98.72075,17.216643,15.714286,0,5,99.936575,6,2,5672,6695,10028,2384,341,51,1,2,1,1,1,1,1,1,1,1,1,1,2,3,1,4,5,1,0',
    CoolWet: '33.125272,636.469248,630.767616,9,1.343488,105,100,2.955048,0,1,0.589824,0,1178.215784,39.792842,4.243642,97.191518,96.47265,22.502031,21.901408,0,5,123.011504,8,2,12430,12668,10511,1555,602,1045,1,2,1,1,1,1,1,1,1,1,1,1,2,3,1,4,3,0,0'
  };
  const REACH_PINNED = { // IslandReachTests.Pinned
    Default: '8,28,0,0,0,0,0,922.335711,1.147902',
    Seed12: '8,28,0,0,0,0,0,772.858298,1.062727',
    SmallNoCliffs: '8,28,0,0,0,0,0,395.148648,1.01727',
    CoolWet: '8,28,0,0,0,0,0,560.053636,1'
  };
  const PROGRAM_PINNED = { // SiteProgramMeasuresTests.Pinned (P4e)
    Default: 'missing= court=MEN:Ok:407.02052+VIT:Ok:110.129326+ORC:Ok:197.376085+WTH:Ok:202.570231+CHO:Ok:372.320109+DRW:Ok:271.074518 ruins=RUIN-01:same:Ok:543.520449+RUIN-02:same:Ok:143.66595+RUIN-03:same:Ok:190.023882+RUIN-04:same:Ok:265.772024+RUIN-05:same:Ok:360.550428+RUIN-06:none (offshore)/neighbour:Ok:264.281406+RUIN-07:- beaches=10:Ok+5:Ok+7:Ok+6:Ok+13:Ok+18:Ok+10:Ok+5:Ok+11:Ok+34+9:Ok+7:Ok+4:Ok+14:Ok+8:Ok+22:Ok+7:Ok+41:Ok+6:Ok+10:Ok+47+5:Ok+4+7:Ok+13:Ok+18:Ok+9:Ok+7:Ok+7:Ok+13:Ok+4:Ok+4:Ok+24+32+8+6+42:Ok+26+39:Ok+8:Ok pen=1 outstations=2/2/1 lines=4/4 adm=0/ placement=0',
    Seed12: 'missing= court=MEN:Ok:424.637961+VIT:Ok:141.341637+ORC:Ok:54.722305+WTH:Ok:172.42738+CHO:Ok:325.317502+DRW:Ok:317.665312 ruins=RUIN-01:same:Ok:526.795741+RUIN-02:neighbour:Ok:115.786645+RUIN-03:neighbour:Ok:65.174643+RUIN-04:neighbour:Ok:190.83566+RUIN-05:same:Ok:317.115028+RUIN-06:none (offshore)/same:Ok:307.408701+RUIN-07:- beaches=14:Ok+18:Ok+8:Ok+4:Ok+6:Ok+4:Ok+4:Ok+4:Ok+7:Ok+4:Ok+6:Ok+6:Ok+15:Ok+12:Ok+7:Ok+16:Ok+5:Ok+5:Ok+29+7+4:Ok+8:Ok+12:Ok+10:Ok+7+13:Ok+5+10+19:Ok+15:Ok+27:Ok+5+18+4 pen=1 outstations=5/5/1 lines=4/4 adm=0/ placement=0',
    SmallNoCliffs: 'missing= court=MEN:Ok:76.736416+VIT:Ok:122.787159+ORC:Ok:107.843507+WTH:Ok:97.101064+CHO:Ok:193.929836+DRW:Ok:98.321058 ruins=RUIN-01:neighbour:Ok:72.783594+RUIN-02:same:Ok:72.208869+RUIN-03:same:Ok:101.329553+RUIN-04:same:Ok:141.308628+RUIN-05:missing+RUIN-06:none (offshore)/same:Ok:108.170316+RUIN-07:- beaches=10:Ok+4:Ok+15:Ok+7:Ok+8+4+6:Ok+7:Ok+8+5:Ok+6:Ok+8 pen=1 outstations=5/5/2 lines=4/4 adm=0/ placement=0',
    CoolWet: 'missing= court=MEN:Ok:296.026215+VIT:Ok:105.017889+ORC:Ok:85.334836+WTH:Ok:96.420797+CHO:Ok:218.141912+DRW:Ok:225.173776 ruins=RUIN-01:same:Ok:350.438816+RUIN-02:same:Ok:92.734041+RUIN-03:same:Ok:98.566+RUIN-04:same:Ok:177.025935+RUIN-05:same:Ok:236.286286+RUIN-06:none (offshore)/same:Ok:216.745717+RUIN-07:- beaches=10:Ok+17:Ok+44+7+4+4+7:Ok+9:Ok+8:Ok+6:Ok+4:Ok+4:Ok+29:Ok+4+17+5:Ok+12:Ok+6:Ok+8:Ok+4:Ok+5+7:Ok+4 pen=1 outstations=3/3/2 lines=4/4 adm=0/ placement=0'
  };
  if (process.argv.includes('--print')) { // new pins, for IslandStatsTests, IslandReachTests, SiteProgramMeasuresTests and this file
    for (const [name, p] of Object.entries(CASES)) {
      const w = G.generate(Object.assign({ keepInternals: true }, p)), S = measure(w), row = statsRow(S), R = reach(w, ANCHOR_KINDS), M = programMeasures(w);
      if (name === 'Default') console.log('columns: ' + row.keys.join(','));
      console.log(`stats ${name}: ${row.vals.join(',')}`);
      console.log(`reach ${name}: ${reachRow(R).join(',')}`);
      console.log(`program ${name}: ${programRow(M).join(',')}`);
      console.log(`pin ${name}: ${programPin(M)}`);
      const V = validate({ S, R, M });
      console.log(`checks ${name}: ${V.passed ? 1 : 0},${V.failures.map(f => f.key).join(';')},${V.warnings.map(f => f.key).join(';')}`);
      V.failures.concat(V.warnings).forEach(f => console.log(`   ${f.key}: ${f.reason}`));
    }
    process.exit(0);
  }
  let bad = 0;
  for (const [name, p] of Object.entries(CASES)) {
    const w = G.generate(Object.assign({ keepInternals: true }, p)), S = measure(w), row = statsRow(S), R = reach(w, ANCHOR_KINDS);
    const want = STATS_PINNED[name].split(','), wrong = [];
    STATS_PINNED_COLS.forEach((k, j) => { if (row.get(k) !== want[j]) wrong.push(`${k}: pinned ${want[j]}, lab ${row.get(k)}`); });
    const rr = reachRow(R).join(','); if (rr !== REACH_PINNED[name]) wrong.push(`reach: pinned ${REACH_PINNED[name]}, lab ${rr}`);
    const M = programMeasures(w), pp = programPin(M); if (pp !== PROGRAM_PINNED[name]) wrong.push(`program: pinned ${PROGRAM_PINNED[name]}, lab ${pp}`);
    // with nothing shut the routes must equal the generator's own walk table (IslandReachTests)
    for (const r of R.routes) if (r.minutesAnyWay !== w.works.walk[r.fromSite][r.toSite]) wrong.push(`${r.from}–${r.to}: walk table differs`);
    const V = validate({ S, R, M });
    console.log(`${name}: ${wrong.length ? 'DIFFERS' : 'matches'} the C# pins (${STATS_PINNED_COLS.length} stats columns, ${REACH_KEYS.length} reach columns, the program pin); checks ${V.passed ? 'pass' : 'FAIL ' + V.failures.map(f => f.key).join(',')}${V.warnings.length ? '; warnings ' + V.warnings.map(f => f.key).join(',') : ''}`);
    wrong.forEach(x => console.log('   ' + x)); bad += wrong.length;
  }
  console.log(bad ? `${bad} differences` : 'All four test islands match.');
  process.exit(bad ? 1 : 0);
}
