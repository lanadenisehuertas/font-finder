// The page works the way the app does: one line, one width, and ink past the width turns red.
const $ = (id) => document.getElementById(id), root = document.documentElement;
const calm = matchMedia("(prefers-reduced-motion: reduce)").matches;
// Characters outside these ranges are in none of the cut-down web fonts here.
const TESTED = /^[\u0020-\u007E\u00A0-\u017F\u2010-\u2026\u2030\u2039\u203A\u20A0-\u20C0\u2122\u2190\u2192\u2212]$/u;
const fonts = Object.entries(await (await fetch("fonts.json")).json()).map(([file, f]) => ({ file, ...f, lacks: ((set) => ({ has: (c) => set.has(c) || !TESTED.test(c) }))(new Set(f.lacks)) }));
for (const f of fonts) if (f.file !== "archivo") document.fonts.add(new FontFace(f.name, `url(fonts/${f.file}.woff2)`, f.file === "anybody" ? { weight: "100 900", stretch: "50% 150%", display: "swap" } : { display: "swap" }));

let px = 320, scale = 1, gutter = 16;
const words = $("words"), line = $("line");

// Rows
const rows = fonts.map((f) => {
  const li = document.createElement("li"), word = document.createElement("span"), facts = document.createElement("span");
  word.className = "word"; word.style.fontFamily = `"${f.name}"`; if (f.file === "anybody" || f.file === "archivo") word.style.fontWeight = 700;
  facts.className = "facts"; li.append(word, facts); $("rows").append(li); return { f, li, word, facts, width: 0 };
});

const text = () => words.value.trim() || "Type your line";
function write(el, s, f) {
  el.replaceChildren(); let run = "";
  for (const ch of s) if (f.lacks.has(ch)) { el.append(run); run = ""; const i = document.createElement("i"); i.textContent = ch; el.append(i); } else run += ch;
  el.append(run);
}
function set() {
  const s = text();
  for (const r of rows) write(r.word, s, r.f);
  for (const id of ["press", "press2"]) $(id).replaceChildren(...PRESS.map(([c, name, size, extra]) => { const e = document.createElement("span"); e.className = c; e.textContent = s; e.style.cssText = `font-family:"${name}";font-size:${size}em;${extra ?? ""}`; return e; }));
  $("stretch").textContent = s; measure();
}
// Three voices, sized so their small letters are the same height: a soft serif, a wide sans and a script.
const PRESS = [["a", "Fraunces", 1], ["b", "Unbounded", .86], ["c", "Pacifico", .98]];

function measure() {
  for (const r of rows) r.width = Math.round(r.word.getBoundingClientRect().width / scale);
  judge();
}
function judge() {
  const only = $("fits").checked, s = text(); let fit = 0;
  for (const r of rows) {
    const over = r.width - px, none = [...new Set(s)].filter((c) => r.f.lacks.has(c)), ok = over <= 0 && !none.length; if (ok) fit++;
    r.li.hidden = only && !ok;
    r.facts.innerHTML = `<b></b>${none.length ? `<em>${none.map((c) => c.replace(/[<&]/g, "")).join(" ")} ${none.length > 1 ? "are" : "is"} missing</em>` : ""}${over > 0 ? `<em>${over} px too wide</em>` : ""}<span>${r.width} px</span>`; r.facts.firstChild.textContent = r.f.name;
  }
  $("tally").textContent = `${fit} of ${rows.length} fit in ${px} px`; $("none").hidden = !(only && fit === 0);
}

// The line
function place(v, quiet) {
  px = Math.round(Math.min(Math.max(v, 80), Math.floor((innerWidth - gutter - 6) / scale), 600));
  root.style.setProperty("--at", `${gutter + px * scale}px`); $("flag").textContent = px;
  line.setAttribute("aria-valuenow", px); line.setAttribute("aria-valuetext", `${px} pixels`); if (!quiet) judge();
}
line.addEventListener("pointerdown", (e) => { line.setPointerCapture(e.pointerId); touched = true; });
line.addEventListener("pointermove", (e) => { if (line.hasPointerCapture(e.pointerId)) place((e.clientX - gutter) / scale); });
line.addEventListener("keydown", (e) => {
  const step = e.shiftKey ? 10 : 1, to = { ArrowLeft: px - step, ArrowDown: px - step, ArrowRight: px + step, ArrowUp: px + step, PageDown: px - 40, PageUp: px + 40, Home: 80, End: 600 }[e.key];
  if (to !== undefined) { e.preventDefault(); touched = true; place(to); }
});
let touched = false;

function ticks() {
  const c = $("ticks"), d = devicePixelRatio || 1, w = c.clientWidth, h = c.clientHeight, g = c.getContext("2d"); c.width = w * d; c.height = h * d; g.scale(d, d);
  g.fillStyle = "#17120F"; g.font = "700 14px Archivo, sans-serif"; const small = scale >= 1.6 ? 5 : 10;
  for (let u = 0; gutter + u * scale < w; u += small) { const x = Math.round(gutter + u * scale), big = u % 100 === 0, mid = u % 50 === 0; g.fillRect(x, h - (big ? 22 : mid ? 15 : u % 10 ? 5 : 9), big ? 2 : 1, 30); if (big && u && (innerWidth > 860 || u > 60) && x > 200 * (innerWidth > 860)) g.fillText(u, x + 6, h - 12); }
}
function size() {
  gutter = parseFloat(getComputedStyle($("form")).marginLeft); scale = Math.max(.9, Math.min((innerWidth - gutter) * .62 / 320, 5)); if (innerWidth < 600) scale = (innerWidth - gutter * 2) * .82 / 320;
  root.style.setProperty("--k", scale); place(px, true); ticks(); measure(); bars();
}

// One font, many widths
const axes = () => { $("stretch").style.fontStretch = $("wdth").value + "%"; $("stretch").style.fontWeight = $("wght").value; $("wdth-n").textContent = $("wdth").value; $("wght-n").textContent = $("wght").value; };
const wide = () => { const r = document.createRange(); r.selectNodeContents($("stretch")); return r.getBoundingClientRect().width / scale; };
for (const id of ["wdth", "wght"]) $(id).addEventListener("input", () => { axes(); $("made").textContent = ""; });
$("make").addEventListener("click", () => {
  const w = $("wdth"), from = +w.value; let best = 50;
  for (let lo = 50, hi = 150; lo <= hi;) { const m = (lo + hi) >> 1; w.value = m; axes(); if (wide() <= px) { best = m; lo = m + 1; } else hi = m - 1; }
  w.value = best; axes(); const over = Math.round(wide() - px);
  $("made").textContent = over > 0 ? `Still ${over} px too wide at its narrowest.` : `Fits at width ${best}.`;
  if (calm) return; const t0 = performance.now(); (function run(t) { const k = Math.min(1, (t - t0) / 420), e = 1 - (1 - k) ** 4; w.value = from + (best - from) * e; axes(); if (k < 1) requestAnimationFrame(run); })(t0);
});

// Numbers, drawn on the same ruler: one unit is one millisecond
const NUMBERS = [["Show the palette", 27], ["Redraw after a keystroke", 61]];
function bars() { $("bars").style.setProperty("--unit", `${scale}px`); $("bars").innerHTML = NUMBERS.map(([n, v]) => `<li><span>${n}: <b>${v} ms</b></span><i style="--v:${v}"></i></li>`).join(""); }

$("form").addEventListener("submit", (e) => e.preventDefault()); $("fits").addEventListener("change", judge); words.addEventListener("input", set); addEventListener("resize", size);
axes(); set(); size(); document.fonts.addEventListener("loadingdone", () => { ticks(); measure(); });

// Once, on arrival: the line slides in from the right so it is clear that it moves.
if (!calm) { const t0 = performance.now(), from = Math.min(470, (innerWidth - gutter - 6) / scale); (function run(t) { if (touched) return; const k = Math.min(1, Math.max(0, (t - t0 - 500) / 900)), e = 1 - (1 - k) ** 4; place(from + (320 - from) * e, k < 1); if (k < 1) requestAnimationFrame(run); })(t0); }
