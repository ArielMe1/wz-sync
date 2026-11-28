// Round 1 (28.11.2026). What this round answers, quoted word for word:
//   "Since we moved to one modpack, Lets take this chance to re-envision the UI for the launcher, with it's functions.
//    Create 5 mockups for the new launcher UI"
// Asks: (1) one modpack, so no Full/Lite choice anywhere; (2) a new UI that still carries every launcher function;
// (3) five mockups = five different directions, each shown with three views (home, review, one more state).
// Kept from the approved L3 design (18.11.2026): English copy, the dark / olive palette, Segoe UI.
// Functions every direction must place: startup update status, review every change (+ SHA-256 details, source, mod page),
// approve & apply, progress, done -> Play (CurseForge or the Minecraft Launcher), manual files, restore backup, sync log,
// log folder, pack default settings, choose / browse profile, standalone setup, launcher self-update, source on GitHub.

const P = { bar: '#18201A', paper: '#202923', surface: '#27312A', soft: '#2D392C', line: '#3D493E', ink: '#E9EDE5',
  muted: '#ADB9AA', accent: '#B3C99B', olive: '#ABC291', onOlive: '#1C2819', amber: '#E5C48A', red: '#F1B1A5', deep: '#1A221C' };

// Real data: the live release 2026.11.27-live-sync.5 (43 managed files, 108,255,244 bytes) and today's LOG.
// The next-update rows are an example: old names/sizes/hashes are real, new versions follow the LOG, new sizes are placeholders.
const NOW = '2026.11.27-live-sync.5', NEXT = '2026.11.28-pack.1';
const CHANGES = [
  { act: 'UPDATE', name: 'Seasonal Foliage', file: 'seasonalfoliage-0.9.2.jar', was: '0.9.1', old: '508 KB', neu: '512 KB', src: 'GitHub', h0: '6078287642b8', h1: '9c1e04d7a2f3' },
  { act: 'UPDATE', name: 'WZ Ragdoll Fix', file: 'wz_ragdollfix-1.2.0.jar', was: '1.0.0', old: '4.4 KB', neu: '6.1 KB', src: 'GitHub', h0: '6f28c7af9867', h1: '1b7d5e90c4aa' },
  { act: 'UPDATE', name: 'WZ Black Market', file: 'wz_blackmarket-0.2.11-TEST.jar', was: '0.2.10', old: '726 KB', neu: '731 KB', src: 'GitHub', h0: 'f7f48ffc8442', h1: '58e2a1c09d3b' },
  { act: 'REMOVE', name: 'Ragdoll Corpse', file: 'ragdoll_corpse.jar', was: '', old: '1.9 MB', neu: '—', src: 'CurseForge', h0: 'a4c19e03b7d2', h1: '—' },
  { act: 'REMOVE', name: 'Sable Player Ragdoll', file: 'sable_player_ragdoll.jar', was: '', old: '612 KB', neu: '—', src: 'CurseForge', h0: '3d8b0f6e2c51', h1: '—' },
  { act: 'REMOVE', name: 'Ragdoll Reactions', file: 'ragdoll_reactions.jar', was: '', old: '240 KB', neu: '—', src: 'CurseForge', h0: 'e07a6c2d9b14', h1: '—' }
];
const SUMMARY = '6 changes  ·  3 updates, 3 removals  ·  1.2 MB to download';   // 512 KB + 6.1 KB + 731 KB = 1.2 MB
const ACT = { ADD: P.accent, UPDATE: P.amber, REMOVE: P.red };
// The last backup: from updating live-sync.4 -> live-sync.5 (real changes from the LOG: Black Market 0.2.9 -> 0.2.10 plus four
// new fix jars). The backup keeps the one replaced file; undoing it is 6 actions. The time is a placeholder.
const BACKUP = { when: '27 Nov, 10:42', before: '2026.11.27-live-sync.4', kept: '1 file kept', undo: 6 };
const UNDO = [['ADD', 'wz_blackmarket-0.2.9-TEST.jar', 'back from backup'], ['REMOVE', 'wz_blackmarket-0.2.10-TEST.jar', 'moved to backup'],
  ['REMOVE', 'wz_drbankfix-1.0.0.jar', 'moved to backup'], ['REMOVE', 'wz_luxfix-1.0.0.jar', 'moved to backup'],
  ['REMOVE', 'wz_ragdollfix-1.0.0.jar', 'moved to backup'], ['REMOVE', 'wz_pipdhfix-1.2.0.jar', 'moved to backup']];

// ---------- shared pieces
function chrome() {
  fill(0, 0, W, 30, P.bar); fill(0, 29, W, 1, P.line);
  rrect(10, 7, 22, 16, 3, P.soft); center('WZ', 21, 9, P.accent, false, 10, 700);
  text('Wars & Zombies Sync', 40, 8, P.muted, false, 12);
  const gx = W - 138;                       // minimise, maximise, close: 46 px each, like Windows
  fill(gx + 17, 15, 12, 1, P.muted); outline(gx + 46 + 17, 9, 11, 11, P.muted);
  ctx.strokeStyle = P.muted; ctx.lineWidth = 1; ctx.beginPath(); ctx.moveTo(gx + 92 + 17, 9); ctx.lineTo(gx + 92 + 28, 20);
  ctx.moveTo(gx + 92 + 28, 9); ctx.lineTo(gx + 92 + 17, 20); ctx.stroke();
}
function btn(label, x, y, w, h, kind = 'secondary', size = 13) {
  const bg = kind === 'primary' ? P.olive : kind === 'danger' ? '#3A2A27' : kind === 'ghost' ? null : P.surface;
  const fg = kind === 'primary' ? P.onOlive : kind === 'danger' ? P.red : kind === 'ghost' ? P.accent : kind === 'off' ? '#6E7A6C' : P.ink;
  if (bg) rrect(x, y, w, h, 5, bg);
  if (kind === 'secondary' || kind === 'off') { ctx.strokeStyle = P.line; ctx.lineWidth = 1; ctx.beginPath(); ctx.roundRect(x + .5, y + .5, w - 1, h - 1, 5); ctx.stroke(); }
  const s = fitText(label, w - 12, size, 600);
  text(s, x + Math.round((w - width(s, size, 600)) / 2), y + Math.round((h - size) / 2) - 1, fg, false, size, 600);
}
function badge(act, x, y, w = 62) {
  rrect(x, y, w, 18, 3, P.deep);
  const s = fitText(act, w - 6, 10, 700); text(s, x + Math.round((w - width(s, 10, 700)) / 2), y + 3, ACT[act], false, 10, 700);
}
function card(x, y, w, h, bg = P.surface) {
  rrect(x, y, w, h, 7, bg); ctx.strokeStyle = P.line; ctx.lineWidth = 1; ctx.beginPath(); ctx.roundRect(x + .5, y + .5, w - 1, h - 1, 7); ctx.stroke();
}
function label(s, x, y, w, color = P.muted, size = 11, weight = 600) { return text(fitText(s, w, size, weight), x, y, color, false, size, weight); }
function dot(x, y, r, color) { ctx.fillStyle = color; ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fill(); }
function check(x, y, color = P.accent) { ctx.strokeStyle = color; ctx.lineWidth = 2; ctx.beginPath(); ctx.moveTo(x, y + 5); ctx.lineTo(x + 4, y + 9); ctx.lineTo(x + 11, y); ctx.stroke(); }
function chip(s, x, y, color, bg = P.deep, size = 11) { const w = width(s, size, 600) + 16; rrect(x, y, w, 20, 10, bg); text(s, x + 8, y + 4, color, false, size, 600); return w; }
function bar(x, y, w, h, f, color = P.olive) { rrect(x, y, w, h, h / 2, P.line); if (f > 0) rrect(x, y, Math.max(h, Math.round(w * f)), h, h / 2, color); }

/** The change table. cols: subset of ['act','file','size','src','page','hash']; widths add up to w. */
function changeTable(x, y, w, opts = {}) {
  const rh = opts.rowH || 34, hashes = !!opts.hashes;
  const cols = hashes
    ? [['act', 'Action', 78], ['file', 'File', 0], ['size', 'Size', 112], ['hash', 'SHA-256 now  →  new', 206], ['src', 'Source', 84]]
    : [['act', 'Action', 78], ['file', 'File', 0], ['size', 'Size', 128], ['src', 'Source', 96], ['page', '', 74]];
  const fixed = cols.reduce((s, c) => s + c[2], 0); cols.find(c => c[2] === 0)[2] = w - fixed;
  card(x, y, w, 30 + rh * CHANGES.length, P.surface);
  fill(x + 1, y + 1, w - 2, 29, P.soft); fill(x + 1, y + 30, w - 2, 1, P.line);
  let cx = x; for (const [, t, cw] of cols) { if (t) label(t, cx + 10, y + 9, cw - 14); cx += cw; }
  CHANGES.forEach((r, i) => {
    const ry = y + 31 + i * rh; if (i) fill(x + 1, ry, w - 2, 1, P.line);
    let cx = x;
    for (const [k, , cw] of cols) {
      const ty = ry + Math.round((rh - 13) / 2);
      if (k === 'act') badge(r.act, cx + 10, ry + Math.round((rh - 18) / 2));
      if (k === 'file') {
        if (opts.names) { text(fitText(r.name, cw - 16, 13, 600), cx + 8, ry + 4, P.ink, false, 13, 600); text(fitText(r.file + (r.was ? '   was ' + r.was : ''), cw - 16, 11), cx + 8, ry + 20, P.muted, false, 11); }
        else { const fs = hashes ? 12 : 13; text(fitText(r.file, cw - 16, fs), cx + 8, ty, P.ink, false, fs); }
      }
      if (k === 'size') text(fitText(r.act === 'REMOVE' ? r.old + '  →  —' : r.old + '  →  ' + r.neu, cw - 14, 12), cx + 10, ty, P.muted, false, 12);
      if (k === 'hash') text(fitText(r.h0 + '…  →  ' + (r.h1 === '—' ? '—' : r.h1 + '…'), cw - 14, 11), cx + 10, ty + 1, P.muted, false, 11);
      if (k === 'src') text(fitText(r.src, cw - 14, 12), cx + 10, ty, P.muted, false, 12);
      if (k === 'page') text(fitText('Mod page', cw - 12, 12, 600), cx + 6, ty, P.accent, false, 12, 600);
      cx += cw;
    }
  });
  return y + 30 + rh * CHANGES.length;
}
function trustNote(x, y, w) { para('Nothing changes until you approve. Every file is checked by size and SHA-256. Old files go to a local backup you can restore.', x, y, w, 2, P.muted, 16, 11); }

// =====================================================================================================================
// A. "One big button" — the status is the screen; one action; everything else is a quiet footer.
function aFrame() {
  fill(0, 0, W, H, P.paper); chrome();
  // footer: secondary functions as links
  fill(0, H - 44, W, 44, P.surface); fill(0, H - 44, W, 1, P.line);
  let x = 28; for (const s of ['Pack settings', 'Sync log', 'Log folder', 'Source on GitHub']) { x += text(s, x, H - 28, P.muted, false, 12, 600) + 22; }
  right('Launcher ' + NOW, W - 28, H - 28, P.muted, false, 11);
}
function bigCheck(cx, cy, s, color) { ctx.strokeStyle = color; ctx.lineWidth = s / 5; ctx.lineCap = 'round'; ctx.lineJoin = 'round'; ctx.beginPath();
  ctx.moveTo(cx - s / 2, cy); ctx.lineTo(cx - s / 8, cy + s * .38); ctx.lineTo(cx + s / 2, cy - s * .36); ctx.stroke(); ctx.lineCap = 'butt'; }
function aHome() {
  aFrame();
  // left: hero
  label('WARS & ZOMBIES', 56, 70, 300, P.accent, 12, 700);
  text('Update ready', 56, 92, P.ink, false, 40, 600);
  text(fitText(NOW + '  →  ' + NEXT, 420, 14), 56, 146, P.muted, false, 14);
  btn('Review & update', 56, 186, 220, 48, 'primary', 16);
  text(fitText('Then press Play in CurseForge.', 300, 12), 56, 246, P.muted, false, 12);
  // the change summary under the button
  card(56, 286, 420, 196);
  label('WHAT CHANGES', 74, 300, 200);
  right('1.2 MB', 458, 300, P.muted, false, 11, 600);
  CHANGES.forEach((r, i) => { const y = 324 + i * 25; badge(r.act, 74, y); text(fitText(r.name, 230, 13), 148, y + 2, P.ink, false, 13); right(r.was ? r.was + ' → ' + r.file.match(/-(\d[\w.]*?)(-TEST)?\.jar$/)[1] : 'removed', 458, y + 3, P.muted, false, 12); });
  // right column: your game + launcher
  card(540, 70, 380, 124);
  label('YOUR GAME', 560, 86, 200);
  text('Wars & Zombies', 560, 106, P.ink, false, 17, 600);
  text(fitText('CurseForge profile  ·  …\\Instances\\Wars & Zombies', 340, 12), 560, 132, P.muted, false, 12);
  btn('Change', 560, 156, 92, 28); btn('Set up standalone', 660, 156, 156, 28);
  card(540, 212, 380, 96);
  label('LAST BACKUP', 560, 228, 200);
  text(fitText(BACKUP.when + '  ·  before ' + BACKUP.before, 340, 14), 560, 248, P.ink, false, 14);
  btn('Restore…', 560, 270, 92, 28);
  card(540, 326, 380, 82, P.soft);
  dot(566, 350, 5, P.amber); label('LAUNCHER UPDATE', 580, 344, 200, P.amber);
  text(fitText('A newer launcher is in this release.', 300, 12), 560, 366, P.ink, false, 12);
  btn('Update launcher', 760, 356, 140, 28);
  trustNote(540, 428, 380);
}
function aReview() {
  aFrame();
  text('Review the update', 40, 54, P.ink, false, 26, 600);
  text(fitText('Wars & Zombies  ·  ' + NOW + '  →  ' + NEXT + '  ·  ' + SUMMARY, 880, 12), 40, 92, P.muted, false, 12);
  changeTable(40, 120, 880, { names: true, rowH: 40 });
  trustNote(40, 404, 520);
  label('Show SHA-256 details', 40, 446, 200, P.accent, 12);
  btn('Back', 660, 430, 90, 38); btn('Approve & update', 760, 430, 160, 38, 'primary');
}
function aDone() {
  aFrame();
  dot(W / 2, 150, 34, P.soft); bigCheck(W / 2, 150, 28, P.accent);
  center('Ready to play', W / 2, 202, P.ink, false, 34, 600);
  center(fitText('Wars & Zombies is on ' + NEXT + ', the latest release.', 600, 14), W / 2, 252, P.muted, false, 14);
  btn('Open CurseForge', W / 2 - 110, 290, 220, 48, 'primary', 16);
  center(fitText('Press Play on the Wars & Zombies profile there. This window can close.', 600, 12), W / 2, 352, P.muted, false, 12);
  card(W / 2 - 230, 392, 460, 58, P.surface);
  text(fitText('6 changes applied. The old files are in a local backup.', 320, 12), W / 2 - 212, 413, P.ink, false, 12);
  btn('Restore…', W / 2 + 128, 405, 84, 30);
}

// =====================================================================================================================
// B. "Sidebar app" — a classic desktop app: pages on the left, the selected page fills the right.
const B_NAV = [['Play', ''], ['Updates', '6'], ['Backups', ''], ['Pack settings', ''], ['Logs', ''], ['Launcher', '1']];
function bFrame(active, upToDate) {
  fill(0, 0, W, H, P.paper); chrome();
  fill(0, 30, 210, H - 30, P.surface); fill(209, 30, 1, H - 30, P.line);
  rrect(20, 48, 34, 34, 6, P.soft); center('WZ', 37, 57, P.accent, false, 13, 700);
  text('Wars & Zombies', 64, 50, P.ink, false, 14, 600); text('Sync', 64, 68, P.muted, false, 11);
  B_NAV.forEach(([s, n], i) => {
    const y = 110 + i * 40;
    if (i === active) { rrect(12, y, 186, 34, 6, P.soft); fill(12, y + 8, 3, 18, P.olive); }
    text(s, 30, y + 9, i === active ? P.ink : P.muted, false, 14, i === active ? 600 : 400);
    if (n && !(upToDate && i === 1)) { const w = width(n, 11, 700) + 14; rrect(186 - w, y + 8, w, 18, 9, i === 5 ? P.amber : P.olive); text(n, 186 - w + 7, y + 11, P.onOlive, false, 11, 700); }
  });
  // profile chip at the bottom of the sidebar
  fill(12, H - 86, 186, 1, P.line);
  label('PROFILE', 24, H - 74, 160);
  text(fitText('Wars & Zombies', 170, 13, 600), 24, H - 56, P.ink, false, 13, 600);
  text(fitText('CurseForge  ·  Change', 170, 11), 24, H - 37, P.muted, false, 11);
}
function bUpdates() {
  bFrame(1);
  text('Updates', 240, 50, P.ink, false, 26, 600);
  chip('Update ready', 240, 92, P.amber); text(fitText(NOW + '  →  ' + NEXT + '  ·  ' + SUMMARY, 560, 12), 352, 95, P.muted, false, 12);
  changeTable(240, 128, 690, { hashes: true });
  label('SHA-256 details on', 240, 386, 200, P.accent, 12);
  trustNote(240, 410, 420);
  btn('Check again', 640, 470, 120, 38); btn('Approve & update', 770, 470, 160, 38, 'primary');
}
function bBackups() {
  bFrame(2);
  text('Backups', 240, 50, P.ink, false, 26, 600);
  para('Each update keeps the files it replaced or removed. Restoring shows the full undo list first and asks you to approve it.', 240, 90, 600, 2, P.muted, 17, 12);
  const rows = [['27 Nov 2026, 10:42', BACKUP.before, '1 file', 'Latest'], ['27 Nov 2026, 02:51', '2026.11.27-live-sync.2', '2 files', ''], ['26 Nov 2026, 22:10', '2026.11.26-hotfix.2', '3 files', '']];
  card(240, 138, 690, 30 + rows.length * 48);
  fill(241, 139, 688, 29, P.soft); fill(241, 168, 688, 1, P.line);
  [['When', 0], ['Pack version before', 230], ['Files kept', 470], ['', 560]].forEach(([t, dx]) => t && label(t, 254 + dx, 147, 200));
  rows.forEach((r, i) => {
    const y = 169 + i * 48; if (i) fill(241, y, 688, 1, P.line);
    text(r[0], 254, y + 17, P.ink, false, 13); text(fitText(r[1], 220, 12), 484, y + 17, P.muted, false, 12); text(r[2], 724, y + 17, P.muted, false, 12);
    if (r[3]) btn('Restore…', 806, y + 9, 108, 30); else text('Older', 838, y + 17, P.muted, false, 12);
  });
  para('Only the latest backup can be restored. Older ones stay on disk; the app never deletes backups.', 240, 330, 600, 2, P.muted, 17, 12);
  btn('Open backup folder', 240, 376, 160, 34);
}
function bPlay() {
  bFrame(0, true);
  text('Play', 240, 50, P.ink, false, 26, 600);
  card(240, 96, 690, 180, P.soft);
  dot(274, 132, 14, P.deep); bigCheck(274, 132, 12, P.accent);
  text('Up to date', 298, 120, P.ink, false, 22, 600);
  text(fitText('Wars & Zombies matches the latest release: ' + NOW + '  ·  43 managed files, 103 MB', 640, 13), 260, 160, P.muted, false, 13);
  btn('Open CurseForge', 260, 200, 200, 46, 'primary', 15);
  text(fitText('then press Play on the profile', 260, 12), 474, 216, P.muted, false, 12);
  card(240, 296, 335, 150);
  label('WHERE YOU PLAY', 258, 312, 200);
  text('CurseForge profile', 258, 334, P.ink, false, 14, 600);
  para('Or play through the official Minecraft Launcher with a separate standalone install.', 258, 356, 300, 2, P.muted, 16, 12);
  btn('Set up standalone', 258, 400, 150, 30);
  card(595, 296, 335, 150);
  label('LAST CHECK', 613, 312, 200);
  text('Today, 14:02', 613, 334, P.ink, false, 14, 600);
  para('Checked when the launcher opened. Nothing was downloaded.', 613, 356, 300, 2, P.muted, 16, 12);
  btn('Check now', 613, 400, 100, 30);
}

// =====================================================================================================================
// C. "Guided steps" — the trust flow is the layout: a step rail that always shows where you are.
const C_STEPS = ['Your game', 'Check', 'Review', 'Update', 'Play'];
function cFrame(step) {
  fill(0, 0, W, H, P.paper); chrome();
  fill(0, 30, W, 74, P.surface); fill(0, 103, W, 1, P.line);
  const x0 = 120, gap = (W - 240) / (C_STEPS.length - 1);
  C_STEPS.forEach((s, i) => {
    const cx = Math.round(x0 + i * gap);
    if (i < C_STEPS.length - 1) fill(cx + 16, 52, Math.round(gap) - 32, 2, i < step ? P.olive : P.line);
    dot(cx, 53, 13, i < step ? P.olive : i === step ? P.soft : P.paper);
    if (i === step) { ctx.strokeStyle = P.olive; ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(cx, 53, 13, 0, Math.PI * 2); ctx.stroke(); }
    if (i < step) check(cx - 6, 48, P.onOlive); else center(String(i + 1), cx, 46, i === step ? P.ink : P.muted, false, 12, 700);
    center(s, cx, 74, i <= step ? P.ink : P.muted, false, 12, i === step ? 600 : 400);
  });
  fill(0, H - 56, W, 56, P.surface); fill(0, H - 56, W, 1, P.line);
  const busy = step === 3;            // while files change, the other actions are off
  let x = 28; for (const s of ['Restore backup', 'Pack settings', 'Logs', 'GitHub']) { x += text(s, x, H - 34, busy ? '#5E6A60' : P.muted, false, 12, 600) + 22; }
  dot(x + 4, H - 27, 4, P.amber); text('Launcher update', x + 14, H - 34, P.amber, false, 12, 600);
}
function cGame() {
  cFrame(0);
  text('Where do you play?', 60, 130, P.ink, false, 26, 600);
  text('One pack for everyone. Pick the game folder this launcher keeps in sync.', 60, 168, P.muted, false, 13);
  const opts = [['Wars & Zombies', 'CurseForge profile', '…\\curseforge\\minecraft\\Instances\\Wars & Zombies', true],
    ['Standalone', 'Official Minecraft Launcher', 'Creates a separate install with NeoForge 21.1.265', false]];
  opts.forEach(([t, k, d, sel], i) => {
    const x = 60 + i * 430; card(x, 200, 410, 120, sel ? P.soft : P.surface);
    if (sel) { ctx.strokeStyle = P.accent; ctx.lineWidth = 1.5; ctx.beginPath(); ctx.roundRect(x + .75, 200.75, 408.5, 118.5, 7); ctx.stroke(); }
    dot(x + 26, 228, 8, P.paper); ctx.strokeStyle = P.muted; ctx.lineWidth = 1; ctx.beginPath(); ctx.arc(x + 26, 228, 8, 0, Math.PI * 2); ctx.stroke();
    if (sel) dot(x + 26, 228, 4, P.accent);
    text(t, x + 44, 219, P.ink, false, 17, 600); label(k.toUpperCase(), x + 44, 246, 340, P.accent, 11);
    para(d, x + 44, 268, 350, 2, P.muted, 16, 12);
  });
  text(fitText('Not listed? ', 200, 12), 60, 340, P.muted, false, 12); text('Browse for a profile folder', 60 + width('Not listed? ', 12), 340, P.accent, false, 12, 600);
  btn('Check for updates', W - 60 - 180, H - 50, 180, 40, 'primary', 14);
}
function cReview() {
  cFrame(2);
  text('Review 6 changes', 60, 124, P.ink, false, 24, 600);
  text(fitText('Wars & Zombies  ·  ' + NOW + '  →  ' + NEXT + '  ·  1.2 MB to download', 700, 12), 60, 158, P.muted, false, 12);
  changeTable(60, 184, 840, { rowH: 36, names: false });
  label('Show SHA-256 details', 60, 438, 200, P.accent, 12);
  btn('Back', W - 60 - 300, H - 50, 100, 40); btn('Approve & update', W - 60 - 190, H - 50, 190, 40, 'primary', 14);
}
function cUpdate() {
  cFrame(3);
  text('Updating', 60, 124, P.ink, false, 24, 600);
  text('Keep Minecraft closed. You can cancel until the files start to change.', 60, 158, P.muted, false, 13);
  const phases = [['Download', 'Done  ·  1.2 MB  ·  3 files', 1, P.accent], ['Check SHA-256 and size', 'Done  ·  3 of 3 match', 1, P.accent],
    ['Back up current files', 'Done  ·  6 files to .wzsync backup', 1, P.accent], ['Apply changes', 'wz_blackmarket-0.2.11-TEST.jar  ·  4 of 6', 0.66, P.olive]];
  phases.forEach(([t, d, f, c], i) => {
    const y = 196 + i * 58; card(60, y, 840, 48);
    if (f >= 1) check(80, y + 18, P.accent); else dot(86, y + 24, 6, P.olive);
    text(t, 108, y + 9, P.ink, false, 14, 600); text(fitText(d, 400, 12), 108, y + 27, P.muted, false, 12);
    bar(560, y + 21, 320, 6, f, c);
  });
  btn('Cancel', W - 60 - 100, H - 50, 100, 40, 'off');
  right('Cancel is off while files are changing.', W - 60 - 116, H - 37, P.muted, false, 12);
}

// =====================================================================================================================
// D. "Dashboard" — every function is a card on one screen; the review opens as a panel over the right side.
function dFrame() {
  fill(0, 0, W, H, P.paper); chrome();
  rrect(28, 46, 30, 30, 6, P.soft); center('WZ', 43, 53, P.accent, false, 12, 700);
  text('Wars & Zombies Sync', 68, 46, P.ink, false, 17, 600);
  text(fitText('Keeps your game in sync with the server pack', 400, 12), 68, 66, P.muted, false, 12);
  right('Source on GitHub', W - 28, 54, P.accent, false, 12, 600);
}
function dCards() {
  const G = { x: 28, y: 96, w: 296, gap: 10, h1: 206, h2: 196 };
  const cx = i => G.x + i * (G.w + G.gap), y2 = G.y + G.h1 + G.gap;
  // 1. pack status (wide on the top row: two columns)
  card(cx(0), G.y, G.w * 2 + G.gap, G.h1, P.soft);
  label('PACK', cx(0) + 20, G.y + 18, 200, P.accent);
  text('Update ready', cx(0) + 20, G.y + 38, P.ink, false, 28, 600);
  text(fitText(NOW + '  →  ' + NEXT, 400, 13), cx(0) + 20, G.y + 78, P.muted, false, 13);
  text(fitText(SUMMARY, 560, 13), cx(0) + 20, G.y + 100, P.ink, false, 13);
  btn('Review & update', cx(0) + 20, G.y + 140, 180, 42, 'primary', 14); btn('Check again', cx(0) + 212, G.y + 140, 120, 42);
  // 2. your game
  card(cx(2), G.y, G.w, G.h1);
  label('YOUR GAME', cx(2) + 18, G.y + 18, 200);
  text('Wars & Zombies', cx(2) + 18, G.y + 38, P.ink, false, 16, 600);
  text(fitText('CurseForge profile', 260, 12), cx(2) + 18, G.y + 62, P.muted, false, 12);
  btn('Open CurseForge', cx(2) + 18, G.y + 92, 260, 34, 'secondary');
  btn('Change profile', cx(2) + 18, G.y + 134, 126, 30); btn('Standalone…', cx(2) + 152, G.y + 134, 126, 30);
  // 3. backups
  card(cx(0), y2, G.w, G.h2);
  label('BACKUPS', cx(0) + 18, y2 + 18, 200);
  text(BACKUP.when, cx(0) + 18, y2 + 38, P.ink, false, 16, 600);
  para('Latest backup, taken when you updated from ' + BACKUP.before + '.', cx(0) + 18, y2 + 62, 260, 2, P.muted, 16, 12);
  btn('Restore…', cx(0) + 18, y2 + 140, 110, 34);
  // 4. pack settings
  card(cx(1), y2, G.w, G.h2);
  label('PACK SETTINGS', cx(1) + 18, y2 + 18, 200);
  text('Recommended defaults', cx(1) + 18, y2 + 38, P.ink, false, 16, 600);
  para('Mod settings plus first-run options and keybinds for the pack. You review every file first.', cx(1) + 18, y2 + 62, 260, 3, P.muted, 16, 12);
  btn('Review settings', cx(1) + 18, y2 + 140, 130, 34);
  // 5. launcher + logs
  card(cx(2), y2, G.w, G.h2);
  label('LAUNCHER', cx(2) + 18, y2 + 18, 200);
  dot(cx(2) + 24, y2 + 47, 5, P.amber); text('Update available', cx(2) + 36, y2 + 38, P.ink, false, 16, 600);
  text(fitText('You have ' + NOW, 260, 12), cx(2) + 18, y2 + 62, P.muted, false, 12);
  btn('Update launcher', cx(2) + 18, y2 + 92, 260, 34);
  btn('Sync log', cx(2) + 18, y2 + 140, 126, 34); btn('Log folder', cx(2) + 152, y2 + 140, 126, 34);
}
function dHome() { dFrame(); dCards(); }
function dPanel(title, sub, body) {
  dFrame(); dCards(); fill(0, 30, W, H - 30, 'rgba(10,14,11,.62)');
  const px = 360; fill(px, 30, W - px, H - 30, P.paper); fill(px, 30, 1, H - 30, P.line);
  text(title, px + 28, 50, P.ink, false, 22, 600); right('✕', W - 24, 54, P.muted, false, 14);
  text(fitText(sub, W - px - 56, 12), px + 28, 84, P.muted, false, 12);
  body(px);
}
function dReview() {
  dPanel('Review the update', NOW + '  →  ' + NEXT + '  ·  6 changes  ·  1.2 MB to download', px => {
    const w = W - px - 56; let y = 112;
    CHANGES.forEach((r, i) => {
      card(px + 28, y, w, 46); badge(r.act, px + 42, y + 14);
      text(fitText(r.name, 300, 13, 600), px + 116, y + 7, P.ink, false, 13, 600);
      text(fitText(r.file + '  ·  ' + r.src, 330, 11), px + 116, y + 25, P.muted, false, 11);
      right(r.act === 'REMOVE' ? r.old : r.old + ' → ' + r.neu, px + 28 + w - 14, y + 16, P.muted, false, 12);
      y += 52;
    });
    label('Show SHA-256 details', px + 28, y + 6, 200, P.accent, 12);
    btn('Approve & update', W - 28 - 170, H - 58, 170, 38, 'primary'); btn('Cancel', W - 28 - 270, H - 58, 90, 38);
  });
}
function dRestore() {
  dPanel('Restore the last backup', 'Puts Wars & Zombies back to ' + BACKUP.before + '. Review all ' + BACKUP.undo + ' undo steps first.', px => {
    const w = W - px - 56; let y = 112;
    UNDO.forEach(([a, f, d]) => { card(px + 28, y, w, 34); badge(a, px + 40, y + 8); text(fitText(f, 300, 12), px + 114, y + 10, P.ink, false, 12); right(d, px + 28 + w - 14, y + 11, P.muted, false, 11); y += 38; });
    text(fitText(BACKUP.undo + ' file actions in all. Check for updates again afterwards.', 500, 12), px + 28, y + 4, P.muted, false, 12);
    para('A file you changed yourself since the update pauses the restore for review instead of being overwritten.', px + 28, y + 30, w, 2, P.muted, 16, 11);
    btn('Restore', W - 28 - 130, H - 58, 130, 38, 'primary'); btn('Cancel', W - 28 - 230, H - 58, 90, 38);
  });
}

// =====================================================================================================================
// E. "Compact companion" — a small, tall window (400 x 500) like a tray utility; one column, details expand in place.
const E = { x: 280, y: 20, w: 400, h: 500 };
function eFrame() {
  fill(0, 0, W, H, '#111613');
  // a dim desktop behind the small window, with its real size noted
  para('Window size: 400 × 500. The other four directions use 960 × 540.', 24, 24, 220, 2, '#5E6A60', 15, 11);
  ctx.save(); ctx.shadowColor = 'rgba(0,0,0,.6)'; ctx.shadowBlur = 24; fill(E.x, E.y, E.w, E.h, P.paper); ctx.restore();
  fill(E.x, E.y, E.w, 30, P.bar); fill(E.x, E.y + 29, E.w, 1, P.line);
  rrect(E.x + 10, E.y + 7, 22, 16, 3, P.soft); center('WZ', E.x + 21, E.y + 9, P.accent, false, 10, 700);
  text('Wars & Zombies Sync', E.x + 40, E.y + 8, P.muted, false, 12);
  right('⋯', E.x + E.w - 46, E.y + 6, P.muted, false, 14); right('✕', E.x + E.w - 14, E.y + 8, P.muted, false, 12);
}
function eMenu() {                  // the ⋯ menu, open
  const mx = E.x + E.w - 210, my = E.y + 32;
  card(mx, my, 200, 214, P.surface);
  ['Change profile…', 'Set up standalone…', 'Pack settings…', 'Restore backup…', 'Sync log', 'Log folder', 'Source on GitHub'].forEach((s, i) => {
    if (i === 3) rrect(mx + 6, my + 6 + i * 29, 188, 27, 4, P.soft);
    text(s, mx + 16, my + 12 + i * 29, P.ink, false, 13);
  });
}
function eHome(menu) {
  eFrame();
  const x = E.x + 24, w = E.w - 48;
  label('WARS & ZOMBIES', x, E.y + 52, 300, P.accent, 11, 700);
  text('Update ready', x, E.y + 70, P.ink, false, 26, 600);
  text(fitText(NOW + '  →  ' + NEXT, w, 12), x, E.y + 106, P.muted, false, 12);
  card(x, E.y + 130, w, 214);
  CHANGES.forEach((r, i) => { const y = E.y + 144 + i * 27; badge(r.act, x + 12, y); text(fitText(r.name, w - 100, 13), x + 84, y + 2, P.ink, false, 13); });
  fill(x + 1, E.y + 313, w - 2, 1, P.line);
  text(fitText('1.2 MB  ·  ', 100, 12), x + 12, E.y + 322, P.muted, false, 12);
  text('Details and SHA-256', x + 12 + width('1.2 MB  ·  ', 12), E.y + 322, P.accent, false, 12, 600);
  btn('Update & play', x, E.y + 356, w, 44, 'primary', 15);
  para('Approving downloads the 6 changes above, checks each file and keeps a backup. Then CurseForge opens.', x, E.y + 410, w, 2, P.muted, 16, 11);
  fill(E.x, E.y + E.h - 46, E.w, 1, P.line);
  text(fitText('Wars & Zombies  ·  CurseForge', 220, 11), x, E.y + E.h - 29, P.muted, false, 11);
  dot(E.x + E.w - 118, E.y + E.h - 23, 4, P.amber); right('Launcher update', E.x + E.w - 24, E.y + E.h - 29, P.amber, false, 11, 600);
  if (menu) eMenu();
}
function eDetails() {
  eFrame();
  const x = E.x + 24, w = E.w - 48;
  text('←  Details', x, E.y + 48, P.accent, false, 13, 600);
  text('6 changes', x, E.y + 72, P.ink, false, 22, 600);
  let y = E.y + 106;
  CHANGES.forEach(r => {
    fill(x, y, w, 1, P.line);
    badge(r.act, x, y + 8); text(fitText(r.name, w - 80, 13, 600), x + 74, y + 6, P.ink, false, 13, 600);
    text(fitText(r.file + '  ·  ' + r.src, w - 80, 11), x + 74, y + 23, P.muted, false, 11);
    text(fitText('SHA-256  ' + r.h0 + '…  →  ' + (r.h1 === '—' ? 'removed' : r.h1 + '…'), w - 80, 10), x + 74, y + 37, '#8D998A', false, 10);
    y += 53;
  });
  btn('Update & play', x, E.y + E.h - 62, w, 44, 'primary', 15);
}

Object.assign(BOARDS, {
  'a-home': { draw: aHome }, 'a-review': { draw: aReview }, 'a-done': { draw: aDone },
  'b-updates': { draw: bUpdates }, 'b-backups': { draw: bBackups }, 'b-play': { draw: bPlay },
  'c-game': { draw: cGame }, 'c-review': { draw: cReview }, 'c-update': { draw: cUpdate },
  'd-home': { draw: dHome }, 'd-review': { draw: dReview }, 'd-restore': { draw: dRestore },
  'e-home': { draw: () => eHome(false) }, 'e-menu': { draw: () => eHome(true) }, 'e-details': { draw: eDetails }
});
