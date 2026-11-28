// Mockup drawing kit. Everything is in logical pixels (W x H); the canvas is (W x SCALE) by (H x SCALE).
// Set window.KIT_CONFIG before loading this file:
//   apps / web:  { W: 960, H: 540, SCALE: 2, pixel: false, font: '"Segoe UI", system-ui, sans-serif', fontSize: 14 }
//   Minecraft:   { W: 640, H: 339, SCALE: 3, pixel: true }  and load ../minecraft/mc-font.js after this file
const KIT = Object.assign({ W: 960, H: 540, SCALE: 2, pixel: false, font: '"Segoe UI", system-ui, sans-serif', fontSize: 14 }, window.KIT_CONFIG || {});
const W = KIT.W, H = KIT.H, SCALE = KIT.SCALE;
const c = document.getElementById('c');
c.width = W * SCALE; c.height = H * SCALE; c.style.width = (W * SCALE) + 'px'; c.style.height = (H * SCALE) + 'px';
const ctx = c.getContext('2d');
ctx.imageSmoothingEnabled = !KIT.pixel;
ctx.scale(SCALE, SCALE);

// ---- images. Pass a file name, or leave src empty to take DATA[name] from the bundle (scripts/bundle-images.ps1).
// Pictures loaded from file:// taint the canvas and the PNG export fails, so real assets go through the data-URI bundle.
const IMG = {};
function load(name, src) {
  src = src || (typeof DATA !== 'undefined' ? DATA[name] : undefined);   // a top-level const is not a window property
  return new Promise(r => { if (!src) return r(); const i = new Image(); i.onload = () => { IMG[name] = i; r(); }; i.onerror = () => r(); i.src = src; });
}
function img(name, x, y, w, h) { const i = IMG[name]; if (!i) { fill(x, y, w, h, 'rgba(255,0,255,.6)'); return; } ctx.drawImage(i, x, y, w ?? i.width, h ?? i.height); }

// ---- text. The default uses a system font; mc-font.js replaces width() and text() with Minecraft's bitmap font.
function fontCss(size, weight) { return (weight || 400) + ' ' + (size || KIT.fontSize) + 'px ' + KIT.font; }
function width(s, size, weight) { ctx.font = fontCss(size, weight); return Math.ceil(ctx.measureText(s).width); }
function text(s, x, y, color = '#FFFFFF', shadow = false, size, weight) {
  ctx.font = fontCss(size, weight); ctx.textBaseline = 'top';
  if (shadow) { ctx.fillStyle = 'rgba(0,0,0,.55)'; ctx.fillText(s, x + 1, y + 1); }
  ctx.fillStyle = color; ctx.fillText(s, x, y);
  return width(s, size, weight);
}
function center(s, cx, y, color, shadow, size, weight) { return text(s, Math.round(cx - width(s, size, weight) / 2), y, color, shadow, size, weight); }
function right(s, rx, y, color, shadow, size, weight) { return text(s, rx - width(s, size, weight), y, color, shadow, size, weight); }
function wrap(s, maxW, size, weight) { const out = []; let line = ''; for (const w of s.split(' ')) { const t = line ? line + ' ' + w : w; if (width(t, size, weight) > maxW && line) { out.push(line); line = w; } else line = t; } out.push(line); return out; }

// ---- the overflow guard: text that would be cut or run past its box THROWS, so the export fails and the picture is
// never shown. Use these for every text that has a box. Fix the layout or the words, never let it clip.
function fitText(s, w, size, weight) { if (width(s, size, weight) > w) throw new Error('text wider than ' + w + 'px: ' + s); return s; }
function fitLines(s, w, max, size, weight) { const l = wrap(s, w, size, weight); if (l.length > max) throw new Error('text needs more than ' + max + ' lines at ' + w + 'px: ' + s); return l; }
function para(s, x, y, w, max, color, step, size, weight) { step = step || Math.round((size || KIT.fontSize) * 1.3); const l = fitLines(s, w, max, size, weight); l.forEach((t, i) => text(t, x, y + i * step, color, false, size, weight)); return y + l.length * step; }
function inside(what, x, y, w, h, bx, by, bw, bh) { if (x < bx || y < by || x + w > bx + bw || y + h > by + bh) throw new Error(what + ' runs outside its box'); }

// ---- shapes
function fill(x, y, w, h, color) { ctx.fillStyle = color; ctx.fillRect(x, y, w, h); }
function outline(x, y, w, h, color) { fill(x, y, w, 1, color); fill(x, y + h - 1, w, 1, color); fill(x, y + 1, 1, h - 2, color); fill(x + w - 1, y + 1, 1, h - 2, color); }
function rrect(x, y, w, h, r, color) { ctx.fillStyle = color; ctx.beginPath(); ctx.roundRect(x, y, w, h, r); ctx.fill(); }
/** A button: its label centred on both axes. Measure, never guess the centre. */
function button(label, x, y, w, h, bg, fg, size, weight) {
  fill(x, y, w, h, bg);
  const s = fitText(label, w - 8, size, weight), th = KIT.pixel ? 7 : (size || KIT.fontSize);
  text(s, x + Math.round((w - width(s, size, weight)) / 2), y + Math.floor((h - th) / 2), fg, false, size, weight);
}
/** Nine-slice an image (edges and centre stretched per slice, like a game's GUI sprites). b = {l, r, t, b}. */
function nine(name, x, y, w, h, b) {
  const im = IMG[name], sw = im.width, sh = im.height;
  const cols = [[0, b.l, x, b.l], [b.l, sw - b.l - b.r, x + b.l, w - b.l - b.r], [sw - b.r, b.r, x + w - b.r, b.r]];
  const rows = [[0, b.t, y, b.t], [b.t, sh - b.t - b.b, y + b.t, h - b.t - b.b], [sh - b.b, b.b, y + h - b.b, b.b]];
  for (const [sx, sW, dx, dW] of cols) for (const [sy, sH, dy, dH] of rows) if (sW > 0 && sH > 0 && dW > 0 && dH > 0) ctx.drawImage(im, sx, sy, sW, sH, dx, dy, dW, dH);
}
/** Draws a region of the canvas again, k times bigger, at (dx, dy): a magnifier for small details. */
function magnify(sx, sy, sw, sh, dx, dy, k) {
  const t = document.createElement('canvas'); t.width = sw * SCALE; t.height = sh * SCALE;
  t.getContext('2d').drawImage(c, sx * SCALE, sy * SCALE, sw * SCALE, sh * SCALE, 0, 0, t.width, t.height);
  fill(dx - 2, dy - 2, sw * k + 4, sh * k + 4, '#F2F2F2'); fill(dx - 1, dy - 1, sw * k + 2, sh * k + 2, '#000');
  const s = ctx.imageSmoothingEnabled; ctx.imageSmoothingEnabled = false; ctx.drawImage(t, 0, 0, t.width, t.height, dx, dy, sw * k, sh * k); ctx.imageSmoothingEnabled = s;
  outline(sx - 1, sy - 1, sw + 2, sh + 2, 'rgba(242,242,242,.9)');
}
/** A callout box explaining part of a board (first line as its title). */
function callout(x, y, w, lines, titleColor = '#FFD54F') {
  const step = Math.round((KIT.pixel ? 10 : KIT.fontSize * 1.35)), h = 8 + lines.length * step;
  fill(x, y, w, h, 'rgba(0,0,0,.8)');
  lines.forEach((l, i) => text(fitText(l, w - 10), x + 5, y + 4 + i * step, i === 0 ? titleColor : '#C8CCD4', true));
  return y + h;
}
const n = v => v.toLocaleString('en-US');
