// Round 2 (28.11.2026). What this round answers, quoted word for word:
//   "Can we not make the launcher a standalone? complete standalone"   and, asked "drop CurseForge or keep both":
//   "Standalone only"
// Asks: (1) no CurseForge anywhere: the launcher installs the whole pack itself; (2) keep the five directions so the owner
// can still pick one; (3) every direction gains the first-run Install state; Play opens the official Minecraft Launcher.
// Round 1 drawings stay untouched; this file reuses its helpers (chrome, btn, badge, card, changeTable, ...).
// Real facts from the code / lock: Minecraft 1.21.1, NeoForge 21.1.265, 206 client mods (569 MB), heap cap 10 GB.
// Proposed (placeholders): the folder %LOCALAPPDATA%\WarsAndZombies and the profile name "Wars & Zombies (WzSync)".

const S = { folder: '%LOCALAPPDATA%\\WarsAndZombies', profile: 'Wars & Zombies (WzSync)', mods: '206 mods  ·  569 MB',
  stack: 'Minecraft 1.21.1  ·  NeoForge 21.1.265', mem: '10 GB' };
const PLAY_NOTE = 'Opens the Minecraft Launcher on the Wars & Zombies profile. Press Play there.';
const INSTALL_STEPS = ['Install NeoForge 21.1.265 with its official installer', 'Download 206 mods and the pack settings',
  'Check every file by size and SHA-256', 'Add the Wars & Zombies profile to the Minecraft Launcher'];
const INSTALL_SHORT = ['Install NeoForge 21.1.265', 'Download 206 mods and settings', 'Check every file by SHA-256', 'Add the Minecraft Launcher profile'];
const NEEDS = ['Minecraft: Java Edition (owned)', 'The official Minecraft Launcher'];

function numbered(steps, x, y, w, color = P.ink, step = 30) {
  steps.forEach((s, i) => { dot(x + 10, y + 9 + i * step, 10, P.soft); center(String(i + 1), x + 10, y + 3 + i * step, P.accent, false, 11, 700);
    text(fitText(s, w - 34, 13), x + 30, y + 2 + i * step, color, false, 13); });
  return y + steps.length * step;
}
function needs(x, y, w) { NEEDS.forEach((s, i) => { check(x, y + 3 + i * 24, P.accent); text(fitText(s, w - 22, 12), x + 20, y + i * 24, P.ink, false, 12); }); }
function folderLine(x, y, w, btnW = 84) {
  rrect(x, y, w - btnW - 8, 30, 5, P.deep); text(fitText(S.folder, w - btnW - 28, 12), x + 10, y + 8, P.ink, false, 12);
  btn('Change…', x + w - btnW, y, btnW, 30);
}

// =====================================================================================================================
// A. One big button
function a2Install() {
  aFrame();
  label('WARS & ZOMBIES', 56, 70, 300, P.accent, 12, 700);
  text('Install the pack', 56, 92, P.ink, false, 40, 600);
  text(fitText(S.stack + '  ·  ' + S.mods, 440, 14), 56, 146, P.muted, false, 14);
  btn('Install', 56, 186, 220, 48, 'primary', 16);
  text(fitText('Mods come from CurseForge, Modrinth and our GitHub releases.', 420, 12), 56, 246, P.muted, false, 12);
  fill(0, H - 44, W, 44, P.surface); fill(0, H - 44, W, 1, P.line);        // footer: nothing to open before install
  let fx = 28; for (const s of ['Pack settings', 'Sync log', 'Log folder']) { fx += text(s, fx, H - 28, '#5E6A60', false, 12, 600) + 22; }
  text('Source on GitHub', fx, H - 28, P.muted, false, 12, 600); right('Launcher ' + NOW, W - 28, H - 28, P.muted, false, 11);
  card(56, 286, 420, 196);
  label('WHAT INSTALL DOES', 74, 300, 300);
  numbered(INSTALL_STEPS, 74, 326, 390, P.ink, 36);
  card(540, 70, 380, 112);
  label('INSTALL FOLDER', 560, 86, 200);
  folderLine(560, 108, 340);
  text(fitText('Its own folder. Your other Minecraft worlds are not touched.', 340, 11), 560, 150, P.muted, false, 11);
  card(540, 200, 380, 104);
  label('YOU NEED', 560, 216, 200);
  needs(560, 240, 340);
  card(540, 322, 380, 86, P.soft);
  label('MEMORY', 560, 338, 200);
  text(fitText('Set to ' + S.mem + ' for this PC', 340, 14), 560, 358, P.ink, false, 14);
  text(fitText('Lower on PCs with less RAM.', 340, 11), 560, 380, P.muted, false, 11);
  installNote(540, 428, 380);
}
function installNote(x, y, w) { para('Every file is checked by size and SHA-256 before the profile is added. Cancel removes a half-finished install.', x, y, w, 2, P.muted, 16, 11); }
function a2Home() {
  aFrame();
  label('WARS & ZOMBIES', 56, 70, 300, P.accent, 12, 700);
  text('Update ready', 56, 92, P.ink, false, 40, 600);
  text(fitText(NOW + '  →  ' + NEXT, 420, 14), 56, 146, P.muted, false, 14);
  btn('Review & update', 56, 186, 220, 48, 'primary', 16);
  text(fitText('Then Play opens the Minecraft Launcher.', 320, 12), 56, 246, P.muted, false, 12);
  card(56, 286, 420, 196);
  label('WHAT CHANGES', 74, 300, 200);
  right('1.2 MB', 458, 300, P.muted, false, 11, 600);
  CHANGES.forEach((r, i) => { const y = 324 + i * 25; badge(r.act, 74, y); text(fitText(r.name, 230, 13), 148, y + 2, P.ink, false, 13); right(r.was ? r.was + ' → ' + r.file.match(/-(\d[\w.]*?)(-TEST)?\.jar$/)[1] : 'removed', 458, y + 3, P.muted, false, 12); });
  card(540, 70, 380, 124);
  label('YOUR INSTALL', 560, 86, 200);
  text('Wars & Zombies', 560, 106, P.ink, false, 17, 600);
  text(fitText('Standalone  ·  memory ' + S.mem + '  ·  Minecraft Launcher', 340, 12), 560, 132, P.muted, false, 12);
  btn('Open folder', 560, 156, 110, 28);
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
function a2Done() {
  aFrame();
  dot(W / 2, 150, 34, P.soft); bigCheck(W / 2, 150, 28, P.accent);
  center('Ready to play', W / 2, 202, P.ink, false, 34, 600);
  center(fitText('Wars & Zombies is on ' + NEXT + ', the latest release.', 600, 14), W / 2, 252, P.muted, false, 14);
  btn('Play', W / 2 - 110, 290, 220, 48, 'primary', 16);
  center(fitText(PLAY_NOTE, 600, 12), W / 2, 352, P.muted, false, 12);
  card(W / 2 - 230, 392, 460, 58, P.surface);
  text(fitText('6 changes applied. The old files are in a local backup.', 320, 12), W / 2 - 212, 413, P.ink, false, 12);
  btn('Restore…', W / 2 + 128, 405, 84, 30);
}

// =====================================================================================================================
// B. Sidebar app
function bFrame2(active, opts = {}) {
  fill(0, 0, W, H, P.paper); chrome();
  fill(0, 30, 210, H - 30, P.surface); fill(209, 30, 1, H - 30, P.line);
  rrect(20, 48, 34, 34, 6, P.soft); center('WZ', 37, 57, P.accent, false, 13, 700);
  text('Wars & Zombies', 64, 50, P.ink, false, 14, 600); text('Sync', 64, 68, P.muted, false, 11);
  const nav = opts.install ? [['Install', '']].concat(B_NAV.map(([s]) => [s, ''])) : B_NAV;
  nav.forEach(([s, n], i) => {
    const y = 110 + i * 40, off = opts.install && i > 0, on = i === active;
    if (on) { rrect(12, y, 186, 34, 6, P.soft); fill(12, y + 8, 3, 18, P.olive); }
    text(s, 30, y + 9, off ? '#5E6A60' : on ? P.ink : P.muted, false, 14, on ? 600 : 400);
    if (n && !(opts.upToDate && s === 'Updates')) { const w = width(n, 11, 700) + 14; rrect(186 - w, y + 8, w, 18, 9, s === 'Launcher' ? P.amber : P.olive); text(n, 186 - w + 7, y + 11, P.onOlive, false, 11, 700); }
  });
  fill(12, H - 86, 186, 1, P.line);
  label('INSTALL', 24, H - 74, 160);
  text(fitText(opts.install ? 'Not installed yet' : 'Standalone', 170, 13, 600), 24, H - 56, P.ink, false, 13, 600);
  text(fitText(opts.install ? 'Pick a folder to start' : 'Memory ' + S.mem + '  ·  Open folder', 170, 11), 24, H - 37, P.muted, false, 11);
}
function b2Install() {
  bFrame2(0, { install: true });
  text('Install', 240, 50, P.ink, false, 26, 600);
  text(fitText('Wars & Zombies  ·  ' + S.stack + '  ·  ' + S.mods, 680, 13), 240, 90, P.muted, false, 13);
  card(240, 120, 690, 92);
  label('INSTALL FOLDER', 258, 136, 200);
  folderLine(258, 158, 654, 90);
  card(240, 226, 335, 176);
  label('WHAT INSTALL DOES', 258, 242, 300);
  numbered(INSTALL_SHORT, 258, 266, 300, P.ink, 30);
  card(595, 226, 335, 176);
  label('YOU NEED', 613, 242, 300);
  needs(613, 266, 300);
  label('MEMORY', 613, 330, 200);
  text(fitText('Set to ' + S.mem + ' for this PC', 300, 13), 613, 350, P.ink, false, 13);
  text(fitText('Lower on PCs with less RAM.', 300, 11), 613, 370, P.muted, false, 11);
  installNote(240, 418, 420);
  btn('Install', 790, 470, 140, 40, 'primary', 14);
}
function b2Play() {
  bFrame2(0, { upToDate: true });
  text('Play', 240, 50, P.ink, false, 26, 600);
  card(240, 96, 690, 180, P.soft);
  dot(274, 132, 14, P.deep); bigCheck(274, 132, 12, P.accent);
  text('Up to date', 298, 120, P.ink, false, 22, 600);
  text(fitText('Wars & Zombies matches the latest release: ' + NOW + '  ·  ' + S.mods, 640, 13), 260, 160, P.muted, false, 13);
  btn('Play', 260, 200, 200, 46, 'primary', 15);
  para(PLAY_NOTE, 474, 206, 420, 2, P.muted, 16, 12);
  card(240, 296, 335, 150);
  label('YOUR INSTALL', 258, 312, 200);
  text('Standalone', 258, 334, P.ink, false, 14, 600);
  para('Profile "' + S.profile + '" in the Minecraft Launcher. Memory ' + S.mem + '.', 258, 356, 300, 2, P.muted, 16, 12);
  btn('Open folder', 258, 400, 110, 30);
  card(595, 296, 335, 150);
  label('LAST CHECK', 613, 312, 200);
  text('Today, 14:02', 613, 334, P.ink, false, 14, 600);
  para('Checked when the launcher opened. Nothing was downloaded.', 613, 356, 300, 2, P.muted, 16, 12);
  btn('Check now', 613, 400, 100, 30);
}
function b2Updates() {
  // the nav index shifts by one in install mode only; here the normal list is used, so Updates is 1
  bFrame2(1);
  text('Updates', 240, 50, P.ink, false, 26, 600);
  chip('Update ready', 240, 92, P.amber); text(fitText(NOW + '  →  ' + NEXT + '  ·  ' + SUMMARY, 560, 12), 352, 95, P.muted, false, 12);
  changeTable(240, 128, 690, { hashes: true });
  label('SHA-256 details on', 240, 386, 200, P.accent, 12);
  trustNote(240, 410, 420);
  btn('Check again', 640, 470, 120, 38); btn('Approve & update', 770, 470, 160, 38, 'primary');
}

// =====================================================================================================================
// C. Guided steps: Install replaces "Your game"
function cFrame2(step, done = []) {
  fill(0, 0, W, H, P.paper); chrome();
  fill(0, 30, W, 74, P.surface); fill(0, 103, W, 1, P.line);
  const steps = ['Install', 'Check', 'Review', 'Update', 'Play'], x0 = 120, gap = (W - 240) / (steps.length - 1);
  steps.forEach((s, i) => {
    const cx = Math.round(x0 + i * gap), ok = i < step;
    if (i < steps.length - 1) fill(cx + 16, 52, Math.round(gap) - 32, 2, ok ? P.olive : P.line);
    dot(cx, 53, 13, ok ? P.olive : i === step ? P.soft : P.paper);
    if (i === step) { ctx.strokeStyle = P.olive; ctx.lineWidth = 2; ctx.beginPath(); ctx.arc(cx, 53, 13, 0, Math.PI * 2); ctx.stroke(); }
    if (ok) check(cx - 6, 48, P.onOlive); else center(String(i + 1), cx, 46, i === step ? P.ink : P.muted, false, 12, 700);
    center(s, cx, 74, i <= step ? P.ink : P.muted, false, 12, i === step ? 600 : 400);
  });
  fill(0, H - 56, W, 56, P.surface); fill(0, H - 56, W, 1, P.line);
  const busy = done === 'busy';
  let x = 28; for (const s of ['Restore backup', 'Pack settings', 'Logs', 'GitHub']) { x += text(s, x, H - 34, busy ? '#5E6A60' : P.muted, false, 12, 600) + 22; }
}
function c2Install() {
  cFrame2(0, 'busy');
  text('Install Wars & Zombies', 60, 124, P.ink, false, 24, 600);
  text(fitText(S.stack + '  ·  ' + S.mods, 700, 13), 60, 158, P.muted, false, 13);
  label('INSTALL FOLDER', 60, 192, 200);
  folderLine(60, 212, 410);
  label('YOU NEED', 60, 262, 200);
  needs(60, 284, 410);
  label('MEMORY', 60, 344, 200);
  text(fitText('Set to ' + S.mem + ' for this PC. Lower on PCs with less RAM.', 410, 12), 60, 364, P.ink, false, 12);
  card(500, 186, 400, 200);
  label('WHAT INSTALL DOES', 520, 202, 300);
  numbered(INSTALL_SHORT, 520, 228, 370, P.ink, 38);
  btn('Install', W - 60 - 180, H - 50, 180, 40, 'primary', 14);
}
function c2Installing() {
  cFrame2(0, 'busy');
  text('Installing', 60, 124, P.ink, false, 24, 600);
  text('Nothing is added to the Minecraft Launcher until every file has passed its check.', 60, 158, P.muted, false, 13);
  const phases = [['Install NeoForge 21.1.265', 'Done  ·  official installer finished', 1, P.accent],
    ['Download mods and settings', '128 of 206  ·  341 MB of 569 MB  ·  create-aeronautics-bundled-1.21.1-1.3.3.jar', 0.62, P.olive],
    ['Check SHA-256 and size', 'Each file is checked as it arrives  ·  128 of 128 match', 0.62, P.olive],
    ['Add the Minecraft Launcher profile', 'Waiting', 0, P.olive]];
  phases.forEach(([t, d, f, c], i) => {
    const y = 196 + i * 58; card(60, y, 840, 48);
    if (f >= 1) check(80, y + 18, P.accent); else dot(86, y + 24, 6, f > 0 ? P.olive : P.line);
    text(t, 108, y + 9, P.ink, false, 14, 600); text(fitText(d, 430, 12), 108, y + 27, P.muted, false, 12);
    bar(560, y + 21, 320, 6, f, c);
  });
  btn('Cancel', W - 60 - 100, H - 50, 100, 40);
  right('Cancel removes the half-finished install.', W - 60 - 116, H - 37, P.muted, false, 12);
}
function c2Play() {
  cFrame2(4);
  dot(W / 2, 176, 30, P.soft); bigCheck(W / 2, 176, 24, P.accent);
  center('Ready to play', W / 2, 222, P.ink, false, 30, 600);
  center(fitText('Wars & Zombies is on ' + NEXT + ', the latest release.', 600, 14), W / 2, 266, P.muted, false, 14);
  btn('Play', W / 2 - 110, 302, 220, 48, 'primary', 16);
  center(fitText(PLAY_NOTE, 600, 12), W / 2, 364, P.muted, false, 12);
  center(fitText('6 changes applied  ·  the old files are in a local backup', 600, 12), W / 2, 404, P.muted, false, 12);
}

// =====================================================================================================================
// D. Dashboard
function dFrame2() {
  fill(0, 0, W, H, P.paper); chrome();
  rrect(28, 46, 30, 30, 6, P.soft); center('WZ', 43, 53, P.accent, false, 12, 700);
  text('Wars & Zombies Sync', 68, 46, P.ink, false, 17, 600);
  text(fitText('Installs and updates the Wars & Zombies pack', 400, 12), 68, 66, P.muted, false, 12);
  right('Source on GitHub', W - 28, 54, P.accent, false, 12, 600);
}
const DG = { x: 28, y: 96, w: 296, gap: 10, h1: 206, h2: 196 };
const dcx = i => DG.x + i * (DG.w + DG.gap), dy2 = DG.y + DG.h1 + DG.gap;
function dLowerCards(installed) {
  card(dcx(0), dy2, DG.w, DG.h2);
  label('BACKUPS', dcx(0) + 18, dy2 + 18, 200);
  if (installed) {
    text(BACKUP.when, dcx(0) + 18, dy2 + 38, P.ink, false, 16, 600);
    para('Latest backup, taken when you updated from ' + BACKUP.before + '.', dcx(0) + 18, dy2 + 62, 260, 2, P.muted, 16, 12);
    btn('Restore…', dcx(0) + 18, dy2 + 140, 110, 34);
  } else {
    text('None yet', dcx(0) + 18, dy2 + 38, '#6E7A6C', false, 16, 600);
    para('Each update keeps the files it replaces, so you can go back.', dcx(0) + 18, dy2 + 62, 260, 2, P.muted, 16, 12);
  }
  card(dcx(1), dy2, DG.w, DG.h2);
  label('PACK SETTINGS', dcx(1) + 18, dy2 + 18, 200);
  text('Recommended defaults', dcx(1) + 18, dy2 + 38, P.ink, false, 16, 600);
  para(installed ? 'Mod settings plus first-run options and keybinds for the pack. You review every file first.'
    : 'Installed with the pack. You can review and re-apply them later.', dcx(1) + 18, dy2 + 62, 260, 3, P.muted, 16, 12);
  if (installed) btn('Review settings', dcx(1) + 18, dy2 + 140, 130, 34);
  card(dcx(2), dy2, DG.w, DG.h2);
  label('LAUNCHER', dcx(2) + 18, dy2 + 18, 200);
  dot(dcx(2) + 24, dy2 + 47, 5, P.amber); text('Update available', dcx(2) + 36, dy2 + 38, P.ink, false, 16, 600);
  text(fitText('You have ' + NOW, 260, 12), dcx(2) + 18, dy2 + 62, P.muted, false, 12);
  btn('Update launcher', dcx(2) + 18, dy2 + 92, 260, 34);
  btn('Sync log', dcx(2) + 18, dy2 + 140, 126, 34, installed ? 'secondary' : 'off'); btn('Log folder', dcx(2) + 152, dy2 + 140, 126, 34, installed ? 'secondary' : 'off');
}
function d2Install() {
  dFrame2();
  card(dcx(0), DG.y, DG.w * 2 + DG.gap, DG.h1, P.soft);
  label('PACK', dcx(0) + 20, DG.y + 18, 200, P.accent);
  text('Not installed yet', dcx(0) + 20, DG.y + 38, P.ink, false, 28, 600);
  text(fitText(S.stack, 400, 13), dcx(0) + 20, DG.y + 78, P.muted, false, 13);
  text(fitText(S.mods + ', from CurseForge, Modrinth and GitHub', 560, 13), dcx(0) + 20, DG.y + 100, P.ink, false, 13);
  btn('Install', dcx(0) + 20, DG.y + 140, 180, 42, 'primary', 14);
  card(dcx(2), DG.y, DG.w, DG.h1);
  label('INSTALL FOLDER', dcx(2) + 18, DG.y + 18, 200);
  right('Change…', dcx(2) + DG.w - 18, DG.y + 18, P.accent, false, 11, 600);
  rrect(dcx(2) + 18, DG.y + 40, 260, 30, 5, P.deep); text(fitText(S.folder, 240, 12), dcx(2) + 28, DG.y + 48, P.ink, false, 12);
  label('YOU NEED', dcx(2) + 18, DG.y + 92, 200);
  needs(dcx(2) + 18, DG.y + 114, 260);
  text(fitText('Memory: ' + S.mem + ' for this PC', 260, 12), dcx(2) + 18, DG.y + 170, P.muted, false, 12);
  dLowerCards(false);
}
function d2Cards() {
  card(dcx(0), DG.y, DG.w * 2 + DG.gap, DG.h1, P.soft);
  label('PACK', dcx(0) + 20, DG.y + 18, 200, P.accent);
  text('Update ready', dcx(0) + 20, DG.y + 38, P.ink, false, 28, 600);
  text(fitText(NOW + '  →  ' + NEXT, 400, 13), dcx(0) + 20, DG.y + 78, P.muted, false, 13);
  text(fitText(SUMMARY, 560, 13), dcx(0) + 20, DG.y + 100, P.ink, false, 13);
  btn('Review & update', dcx(0) + 20, DG.y + 140, 180, 42, 'primary', 14); btn('Check again', dcx(0) + 212, DG.y + 140, 120, 42);
  card(dcx(2), DG.y, DG.w, DG.h1);
  label('YOUR INSTALL', dcx(2) + 18, DG.y + 18, 200);
  text('Standalone', dcx(2) + 18, DG.y + 38, P.ink, false, 16, 600);
  text(fitText('Memory ' + S.mem + '  ·  Minecraft Launcher', 260, 12), dcx(2) + 18, DG.y + 62, P.muted, false, 12);
  btn('Play', dcx(2) + 18, DG.y + 92, 260, 34, 'off');
  text(fitText('Update first to join the server.', 260, 11), dcx(2) + 18, DG.y + 132, P.muted, false, 11);
  btn('Open folder', dcx(2) + 18, DG.y + 156, 126, 30);
  dLowerCards(true);
}
function d2Home() { dFrame2(); d2Cards(); }
function d2Review() {
  dFrame2(); d2Cards(); fill(0, 30, W, H - 30, 'rgba(10,14,11,.62)');
  const px = 360; fill(px, 30, W - px, H - 30, P.paper); fill(px, 30, 1, H - 30, P.line);
  text('Review the update', px + 28, 50, P.ink, false, 22, 600); right('✕', W - 24, 54, P.muted, false, 14);
  text(fitText(NOW + '  →  ' + NEXT + '  ·  6 changes  ·  1.2 MB to download', W - px - 56, 12), px + 28, 84, P.muted, false, 12);
  const w = W - px - 56; let y = 112;
  CHANGES.forEach(r => {
    card(px + 28, y, w, 46); badge(r.act, px + 42, y + 14);
    text(fitText(r.name, 300, 13, 600), px + 116, y + 7, P.ink, false, 13, 600);
    text(fitText(r.file + '  ·  ' + r.src, 330, 11), px + 116, y + 25, P.muted, false, 11);
    right(r.act === 'REMOVE' ? r.old : r.old + ' → ' + r.neu, px + 28 + w - 14, y + 16, P.muted, false, 12);
    y += 52;
  });
  label('Show SHA-256 details', px + 28, y + 6, 200, P.accent, 12);
  btn('Approve & update', W - 28 - 170, H - 58, 170, 38, 'primary'); btn('Cancel', W - 28 - 270, H - 58, 90, 38);
}

// =====================================================================================================================
// E. Compact companion
function e2Install() {
  eFrame();
  const x = E.x + 24, w = E.w - 48;
  label('WARS & ZOMBIES', x, E.y + 52, 300, P.accent, 11, 700);
  text('Install the pack', x, E.y + 70, P.ink, false, 26, 600);
  text(fitText(S.stack, w, 12), x, E.y + 106, P.muted, false, 12);
  card(x, E.y + 130, w, 200);
  label('INSTALL FOLDER', x + 12, E.y + 144, 200);
  folderLine(x + 12, E.y + 164, w - 24, 80);
  label('SIZE', x + 12, E.y + 210, 200);
  text(fitText(S.mods + ', plus Minecraft and NeoForge', w - 24, 12), x + 12, E.y + 228, P.ink, false, 12);
  label('YOU NEED', x + 12, E.y + 254, 200);
  needs(x + 12, E.y + 274, w - 24);
  btn('Install', x, E.y + 346, w, 44, 'primary', 15);
  para('Every file is checked by size and SHA-256. Then the Wars & Zombies profile is added to the Minecraft Launcher.', x, E.y + 402, w, 3, P.muted, 16, 11);
}
function e2Home(menu) {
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
  para('Approving downloads the 6 changes above, checks each file and keeps a backup. Then the Minecraft Launcher opens.', x, E.y + 410, w, 2, P.muted, 16, 11);
  fill(E.x, E.y + E.h - 46, E.w, 1, P.line);
  text(fitText('Standalone  ·  memory ' + S.mem, 220, 11), x, E.y + E.h - 29, P.muted, false, 11);
  dot(E.x + E.w - 118, E.y + E.h - 23, 4, P.amber); right('Launcher update', E.x + E.w - 24, E.y + E.h - 29, P.amber, false, 11, 600);
  if (menu) {
    const mx = E.x + E.w - 210, my = E.y + 32;
    card(mx, my, 200, 185, P.surface);
    ['Open game folder', 'Pack settings…', 'Restore backup…', 'Sync log', 'Log folder', 'Source on GitHub'].forEach((s, i) => {
      if (i === 2) rrect(mx + 6, my + 6 + i * 29, 188, 27, 4, P.soft);
      text(s, mx + 16, my + 12 + i * 29, P.ink, false, 13);
    });
  }
}

Object.assign(BOARDS, {
  'a2-install': { draw: a2Install }, 'a2-home': { draw: a2Home }, 'a2-done': { draw: a2Done },
  'b2-install': { draw: b2Install }, 'b2-play': { draw: b2Play }, 'b2-updates': { draw: b2Updates },
  'c2-install': { draw: c2Install }, 'c2-installing': { draw: c2Installing }, 'c2-play': { draw: c2Play },
  'd2-install': { draw: d2Install }, 'd2-home': { draw: d2Home }, 'd2-review': { draw: d2Review },
  'e2-install': { draw: e2Install }, 'e2-home': { draw: () => e2Home(false) }, 'e2-menu': { draw: () => e2Home(true) }
});
