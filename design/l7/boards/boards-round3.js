// Round 3 (29.11.2026). Verdicts on round 2: A, B, D, E "Drop it". C "Change it", note word for word:
//   "We want to work from here on this version of the launcher, We would like to have new colors & Theme, A ram slider,
//    depending on ram available in system, Show how much ram is recommended on that slider, Dont forget that the launcher
//    should fetch updates for both it, and modpack every time it is openned, and we should have a button for fetching
//    releases when it already is open. If launcher is open for a long time, it should refresh the fetch to check for
//    updates on its own"
// Checklist: (1) C (guided steps) only from now on; (2) new colors + theme: three options to pick from, the dark/olive
// look is replaced; (3) RAM slider whose range follows the PC's RAM; (4) recommended amount marked on the slider;
// (5) every start checks BOTH the launcher and the pack; (6) a "Check now" button while open; (7) automatic re-check
// while the launcher stays open (every 30 minutes).
// Real: this PC has 31 GB RAM; today's rule recommends 2/3 of RAM capped at 10 GB -> 10 GB. Bahnschrift ships with
// Windows 10/11, so WPF can use it for headings.

const THEMES = {
  rust: { bar: '#141110', paper: '#1B1714', surface: '#241E1A', soft: '#2E2620', line: '#3E332B', ink: '#F0E8DE', muted: '#B4A698',
    accent: '#E8844A', olive: '#D9622B', onOlive: '#1A120C', amber: '#E8B04A', red: '#F08A78', deep: '#15110E', add: '#A9CC86', stripe: null },
  steel: { bar: '#0F1317', paper: '#151A20', surface: '#1C232B', soft: '#243039', line: '#33404C', ink: '#E7ECF1', muted: '#9DAAB8',
    accent: '#F2B233', olive: '#F2B233', onOlive: '#16130A', amber: '#8EC1EA', red: '#F2897A', deep: '#10151A', add: '#93D19A', stripe: '#F2B233' },
  sand: { bar: '#D6CBB3', paper: '#ECE5D6', surface: '#F6F1E6', soft: '#E3D9C4', line: '#CBBEA3', ink: '#2B2419', muted: '#6B604E',
    accent: '#A4471B', olive: '#A4471B', onOlive: '#FFF5EA', amber: '#8A5A0B', red: '#A3271A', deep: '#E6DCC7', add: '#3E6B2B', stripe: null }
};
function useTheme(name) { const t = THEMES[name]; Object.assign(P, t); Object.assign(ACT, { ADD: t.add, UPDATE: t.amber, REMOVE: t.red }); }
const BODY_FONT = KIT.font;
function head(s, x, y, size, color = P.ink, w = W) {      // headings in Bahnschrift (a Windows font, so WPF can use it too)
  KIT.font = 'Bahnschrift, "Segoe UI", sans-serif';
  const r = text(fitText(s, w, size, 600), x, y, color, false, size, 600);
  KIT.font = BODY_FONT; return r;
}
function headC(s, cx, y, size, color = P.ink) { KIT.font = 'Bahnschrift, "Segoe UI", sans-serif'; center(s, cx, y, color, false, size, 600); KIT.font = BODY_FONT; }

// Example clock: opened at 14:02, auto re-check every 30 minutes.
const CHECK = { opened: '14:02', next: '14:32', every: '30 minutes' };
const PC = { ram: 31, max: 23, rec: 10, min: 4 };          // slider: 4 GB .. RAM - 8 GB; recommended = today's rule

// ---------- frame: step rail, the update status strip, footer
function c3Frame(step, status, opts = {}) {
  fill(0, 0, W, H, P.paper); chrome();
  if (P.stripe) for (let x = -20; x < W; x += 16) { ctx.fillStyle = P.stripe; ctx.beginPath(); ctx.moveTo(x, 30); ctx.lineTo(x + 8, 30); ctx.lineTo(x + 5, 33); ctx.lineTo(x - 3, 33); ctx.fill(); }
  fill(0, 33, W, 66, P.surface);
  const steps = ['Install', 'Check', 'Review', 'Update', 'Play'], x0 = 120, gap = (W - 240) / (steps.length - 1);
  steps.forEach((s, i) => {
    const cx = Math.round(x0 + i * gap), ok = i < step;
    if (i < steps.length - 1) fill(cx + 16, 53, Math.round(gap) - 32, 2, ok ? P.olive : P.line);
    dot(cx, 54, 13, ok ? P.olive : i === step ? P.soft : P.paper);
    if (i === step) { ctx.strokeStyle = P.olive; ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(cx, 54, 13, 0, Math.PI * 2); ctx.stroke(); }
    if (ok) check(cx - 6, 49, P.onOlive); else center(String(i + 1), cx, 47, i === step ? P.ink : P.muted, false, 12, 700);
    center(s, cx, 75, i <= step ? P.ink : P.muted, false, 12, i === step ? 600 : 400);
  });
  // status strip: both checks, when, the next automatic check, and Check now
  fill(0, 99, W, 34, P.soft); fill(0, 99, W, 1, P.line); fill(0, 132, W, 1, P.line);
  let x = 28;
  for (const [what, state, color] of status) {
    dot(x + 4, 116, 4, color); x += 14;
    x += text(what, x, 109, P.muted, false, 12, 600) + 6;
    x += text(state, x, 109, P.ink, false, 12) + 26;
  }
  const bx = W - 28 - 96;
  btn('↻  Check now', bx, 105, 96, 22, 'secondary', 12);
  right(opts.checked || ('Checked ' + CHECK.opened + '  ·  next check ' + CHECK.next), bx - 12, 109, P.muted, false, 11);
  // footer
  fill(0, H - 56, W, 56, P.surface); fill(0, H - 56, W, 1, P.line);
  const off = opts.footerOff ? P.line : P.muted;
  let fx = 28; for (const s of ['Restore backup', 'Pack settings', 'Logs', 'GitHub']) { fx += text(s, fx, H - 34, off, false, 12, 600) + 22; }
}

/** The RAM slider: range follows this PC, the recommended amount is marked on it. */
function ramSlider(x, y, w, value) {
  const gb = v => x + Math.round((v - PC.min) / (PC.max - PC.min) * w);
  rrect(x, y + 10, w, 6, 3, P.line);
  rrect(x, y + 10, gb(value) - x, 6, 3, P.olive);
  // recommended marker + label above it
  const rx = gb(PC.rec); fill(rx - 1, y + 2, 2, 22, P.ink);
  const lbl = 'Recommended  ' + PC.rec + ' GB'; const lw = width(lbl, 11, 700) + 14;
  rrect(rx - lw / 2, y - 22, lw, 20, 10, P.deep); center(lbl, rx, y - 18, P.ink, false, 11, 700);
  // thumb
  dot(gb(value), y + 13, 9, P.olive); dot(gb(value), y + 13, 4, P.onOlive);
  // ticks
  for (const v of [PC.min, 8, 12, 16, 20, PC.max]) { const tx = gb(v); fill(tx, y + 24, 1, 5, P.muted); center(v + ' GB', tx, y + 32, P.muted, false, 10); }
}
function ramCard(x, y, w, value, title = 'MEMORY FOR MINECRAFT') {
  card(x, y, w, 138);
  label(title, x + 18, y + 14, 260);
  right(value + ' GB', x + w - 18, y + 10, P.ink, false, 18, 700);
  ramSlider(x + 24, y + 60, w - 48, value);
  text(fitText('Your PC has ' + PC.ram + ' GB. The slider stops at ' + PC.max + ' GB so Windows keeps 8 GB.', w - 36, 11), x + 18, y + 116, P.muted, false, 11);
}

// ---------- the four screens of C
const ST_START = [['Launcher', NOW + '  ·  up to date', null], ['Pack', 'not installed', null]];
function c3Install() {
  const st = [['Launcher', 'up to date', P.add], ['Pack', 'not installed yet', P.muted]];
  c3Frame(0, st, { footerOff: true });
  head('Install Wars & Zombies', 60, 152, 26);
  text(fitText(S.stack + '  ·  ' + S.mods, 520, 13), 60, 186, P.muted, false, 13);
  label('INSTALL FOLDER', 60, 218, 200);
  folderLine(60, 236, 410);
  label('YOU NEED', 60, 284, 200);
  needs(60, 304, 410);
  ramCard(500, 152, 400, PC.rec);
  card(500, 302, 400, 130);
  label('WHAT INSTALL DOES', 518, 316, 300);
  numbered(INSTALL_SHORT, 518, 338, 370, P.ink, 23);
  btn('Install', W - 60 - 180, H - 48, 180, 38, 'primary', 14);
}
function c3Check() {
  const st = [['Launcher', 'update ready', P.amber], ['Pack', '6 changes', P.amber]];
  c3Frame(1, st);
  head('Updates found', 60, 152, 26);
  text(fitText('Checked when the launcher opened at ' + CHECK.opened + '. While it stays open it checks again every ' + CHECK.every + '.', 840, 13), 60, 186, P.muted, false, 13);
  // launcher row
  card(60, 216, 840, 92);
  label('LAUNCHER', 80, 232, 200, P.accent);
  head('New launcher in ' + NEXT, 80, 250, 17, P.ink, 560);
  text(fitText('You have ' + NOW + '. It downloads, checks its SHA-256, swaps itself and restarts.', 560, 12), 80, 278, P.muted, false, 12);
  btn('Update launcher', 740, 244, 140, 36, 'secondary');
  // pack row
  card(60, 320, 840, 92);
  label('PACK', 80, 336, 200, P.accent);
  head('6 changes  ·  1.2 MB', 80, 354, 17);
  text(fitText(NOW + '  →  ' + NEXT + '  ·  3 updates, 3 removals', 560, 12), 80, 382, P.muted, false, 12);
  btn('Review changes', 740, 348, 140, 36, 'primary');
  text(fitText('Do them in either order. Updating the launcher restarts it, and it checks again when it opens.', 840, 12), 60, 428, P.muted, false, 12);
}
function c3Review() {
  const st = [['Launcher', 'up to date', P.add], ['Pack', '6 changes', P.amber]];
  c3Frame(2, st);
  head('Review 6 changes', 60, 148, 24);
  text(fitText('Wars & Zombies  ·  ' + NOW + '  →  ' + NEXT + '  ·  1.2 MB to download', 700, 12), 60, 178, P.muted, false, 12);
  changeTable(60, 200, 840, { rowH: 32 });
  label('Show SHA-256 details', 60, 432, 200, P.accent, 12);
  btn('Back', W - 60 - 300, H - 48, 100, 38); btn('Approve & update', W - 60 - 190, H - 48, 190, 38, 'primary', 14);
}
function c3Play() {
  const st = [['Launcher', 'up to date', P.add], ['Pack', 'up to date', P.add]];
  c3Frame(4, st, { checked: 'Checked again automatically ' + CHECK.next + '  ·  next check 15:02' });
  dot(140, 200, 30, P.soft); bigCheck(140, 200, 24, P.add);
  head('Ready to play', 190, 166, 28);
  text(fitText('On ' + NEXT + ', the latest release.', 250, 13), 190, 202, P.muted, false, 13);
  btn('Play', 60, 250, 380, 48, 'primary', 16);
  para(PLAY_NOTE, 60, 310, 380, 2, P.muted, 16, 12);
  text(fitText('6 changes applied  ·  the old files are in a local backup', 380, 12), 60, 360, P.muted, false, 12);
  ramCard(500, 152, 400, 12, 'MEMORY FOR MINECRAFT  ·  CHANGE ANY TIME');
  card(500, 302, 400, 92);
  label('YOUR INSTALL', 518, 316, 200);
  text(fitText(S.folder, 360, 13), 518, 336, P.ink, false, 13);
  text(fitText('Profile "' + S.profile + '" in the Minecraft Launcher', 360, 11), 518, 358, P.muted, false, 11);
  label('Open folder', 518, 376, 200, P.accent, 11);
}

const withTheme = (name, draw) => () => { useTheme(name); draw(); };
Object.assign(BOARDS, {
  'c3-install-rust': { draw: withTheme('rust', c3Install) }, 'c3-check-rust': { draw: withTheme('rust', c3Check) },
  'c3-review-rust': { draw: withTheme('rust', c3Review) }, 'c3-play-rust': { draw: withTheme('rust', c3Play) },
  'c3-review-steel': { draw: withTheme('steel', c3Review) }, 'c3-review-sand': { draw: withTheme('sand', c3Review) },
  'c3-check-steel': { draw: withTheme('steel', c3Check) }, 'c3-check-sand': { draw: withTheme('sand', c3Check) }
});
