// The page is a sheet of paper on a board. Dragging the edge changes the width every line has to fit into.
const $ = (id) => document.getElementById(id), root = document.documentElement, less = matchMedia("(prefers-reduced-motion: reduce)"); let calm = less.matches;
// Characters outside these ranges are in none of the cut-down web fonts here.
const TESTED = /^[\u0020-\u007E\u00A0-\u017F\u2010-\u2026\u2030\u2039\u203A\u20A0-\u20C0\u2122\u2190\u2192\u2212]$/u;
const fonts = Object.entries(await (await fetch("fonts.json")).json()).map(([file, f]) => { const set = new Set(f.lacks); return { file, name: f.name, lacks: (c) => set.has(c) || !TESTED.test(c) }; });
for (const f of fonts) if (!["archivo", "anybody", "unbounded"].includes(f.file)) document.fonts.add(new FontFace(f.name, `url(fonts/${f.file}.woff2)`, { display: "swap" }));

let px = 320, scale = 1, gutter = 16, touched = false;
const words = $("words"), edge = $("edge"), stocks = ["chalk", "sage", "blush", "manila", "putty"];
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text) e.textContent = text; return e; };

const rows = fonts.map((f, i) => {
  const li = el("li"), paper = el("div", `sheet ${stocks[i % stocks.length]}`), word = el("span", "word cut"), inner = el("span"), facts = el("span", "facts cut");
  word.style.fontFamily = `"${f.name}"`; word.style.fontWeight = { anybody: 700, archivo: 600, unbounded: 800 }[f.file] ?? 400; word.append(inner); li.append(paper, word, facts); $("rows").append(li);
  return { f, li, inner, facts, width: 0 };
});

const text = () => words.value.trim() || "Type your line";
function set() {
  const s = text();
  for (const r of rows) r.inner.replaceChildren(...Array.from(s, (c) => r.f.lacks(c) ? el("i", "", c) : c));
  $("stretch").textContent = s; measure();
}
function measure() { for (const r of rows) r.width = Math.round(r.inner.getBoundingClientRect().width / scale); judge(); }
function judge() {
  const only = $("fits").checked, s = text(); let fit = 0;
  for (const r of rows) {
    const over = r.width - px, none = [...new Set(s)].filter(r.f.lacks), ok = over <= 0 && !none.length; if (ok) fit++;
    r.li.hidden = only && !ok; r.facts.replaceChildren(el("b", "", r.f.name), `  ${[over > 0 ? `${over} px too wide` : `${r.width} px`, none.length ? `no ${none.join(" ")}` : ""].filter(Boolean).join(", ")}`);
    for (const i of r.inner.querySelectorAll("i")) i.classList.toggle("off", i.offsetLeft > px * scale);
  }
  $("tally").textContent = `${fit} of ${rows.length} fit in ${px} px`; $("none").hidden = !(only && fit === 0);
}

// The second line of the headline is one variable font. Its width setting follows the paper, so it always fills the sheet.
let steps = [];
function learn() { const h = $("l2"); steps = []; for (let w = 50; w <= 150; w += 10) { h.style.fontStretch = w + "%"; steps.push([w, h.getBoundingClientRect().width / scale]); } follow(); }
function follow() {
  if (!steps.length) return; const want = px; let w = 50;
  if (want >= steps.at(-1)[1]) w = 150; else for (let i = 1; i < steps.length; i++) if (want >= steps[i - 1][1] && want < steps[i][1]) w = steps[i - 1][0] + 10 * (want - steps[i - 1][1]) / (steps[i][1] - steps[i - 1][1]);
  $("l2").style.fontStretch = w.toFixed(1) + "%";
}

function place(v, quiet) {
  px = Math.round(Math.min(Math.max(v, 80), Math.floor((innerWidth - gutter - 6) / scale), 600)); root.style.setProperty("--at", `${gutter + px * scale}px`);
  $("flag").textContent = px; edge.setAttribute("aria-valuenow", px); edge.setAttribute("aria-valuetext", `${px} pixels`); follow(); if (!quiet) judge();
}
// The grip drags with anything. With a mouse so does the lettering, where a finger would be scrolling.
for (const e of [edge, document.querySelector("h1"), $("rows"), $("stretch")]) {
  e.addEventListener("pointerdown", (p) => { if (e !== edge && (p.pointerType !== "mouse" || p.button)) return; e.setPointerCapture(p.pointerId); touched = true; if (e !== edge) { p.preventDefault(); place((p.clientX - gutter) / scale); } });
  e.addEventListener("pointermove", (p) => { if (e.hasPointerCapture(p.pointerId)) place((p.clientX - gutter) / scale); });
}
edge.addEventListener("keydown", (e) => {
  const step = e.shiftKey ? 10 : 1, to = { ArrowLeft: px - step, ArrowDown: px - step, ArrowRight: px + step, ArrowUp: px + step, PageDown: px - 40, PageUp: px + 40, Home: 80, End: 600 }[e.key];
  if (to !== undefined) { e.preventDefault(); touched = true; place(to); }
});

function ticks() {
  const c = $("ticks"), d = devicePixelRatio || 1, w = c.clientWidth, h = c.clientHeight, g = c.getContext("2d"), wide = innerWidth > 860; c.width = w * d; c.height = h * d; g.scale(d, d); g.fillStyle = "#211f1c"; g.font = "600 14px Archivo, sans-serif";
  for (let u = 0; gutter + u * scale < w; u += scale >= 1.6 ? 5 : 10) { const x = Math.round(gutter + u * scale), big = u % 100 === 0, mid = u % 50 === 0; g.fillRect(x, h - (big ? 20 : mid ? 14 : u % 10 ? 5 : 9), 1, 30); if (big && u && x > (wide ? 200 : 60)) g.fillText(u, x + 5, h - 11); }
}
function size() {
  gutter = parseFloat(getComputedStyle(document.querySelector("h1")).paddingLeft); scale = innerWidth < 600 ? (innerWidth - gutter * 2) * .8 / 320 : Math.max(.9, Math.min((innerWidth - gutter) * .62 / 320, 5));
  root.style.setProperty("--u", `${scale}px`); learn(); place(px, true); ticks(); measure();
}

const axes = () => { for (const [id, css] of [["wdth", "fontStretch"], ["wght", "fontWeight"]]) { $("stretch").style[css] = $(id).value + (id === "wdth" ? "%" : ""); $(id + "-n").textContent = Math.round($(id).value); } };
const wide = () => { const r = document.createRange(); r.selectNodeContents($("stretch")); return r.getBoundingClientRect().width / scale; };
for (const id of ["wdth", "wght"]) $(id).addEventListener("input", () => { axes(); $("made").textContent = ""; });
$("make").addEventListener("click", () => {
  const w = $("wdth"), from = +w.value; let best = 50;
  for (let lo = 50, hi = 150; lo <= hi;) { const m = (lo + hi) >> 1; w.value = m; axes(); if (wide() <= px) { best = m; lo = m + 1; } else hi = m - 1; }
  w.value = best; axes(); const over = Math.round(wide() - px); $("made").textContent = over > 0 ? `Still ${over} px too wide at its narrowest.` : `It fits at width ${best}.`;
  if (calm) return; const t0 = performance.now(); (function run(t) { const k = Math.min(1, (t - t0) / 300); w.value = from + (best - from) * (1 - (1 - k) ** 4); axes(); if (k < 1) requestAnimationFrame(run); })(t0);
});

// Median times in milliseconds from docs/TEST-REPORT.md
for (const [name, ms, stock] of [["to show the window", 25, "manila"], ["to redraw the list after a keystroke", 34, "blush"]]) { const li = el("li"), i = el("i", stock), t = el("span"); i.style.setProperty("--v", ms); t.append(el("b", "", `${ms} ms`), ` ${name}`); li.append(i, t); $("bars").append(li); }

$("form").addEventListener("submit", (e) => e.preventDefault()); $("fits").addEventListener("change", () => { if (calm || !document.startViewTransition) return judge(); rows.forEach((r, i) => r.li.style.viewTransitionName = `row${i}`); document.startViewTransition(judge).finished.finally(() => rows.forEach((r) => r.li.style.viewTransitionName = "")); }); words.addEventListener("input", set); addEventListener("resize", size);
axes(); set(); size(); let settle = 0, slow = false;
document.fonts.addEventListener("loadingdone", (e) => { slow ||= e.fontfaces.some((f) => /Anybody|Archivo/.test(f.family)); clearTimeout(settle); settle = setTimeout(() => { if (slow) { ticks(); learn(); } slow = false; measure(); }, 80); });

// ---- Motion. Nothing below runs when the visitor has asked for less of it. ----
const still = new Set(), hold = (id, on) => { on ? still.add(id) : still.delete(id); const b = document.querySelector(`[data-hold="${id}"]`); b.textContent = on ? "Play" : "Pause"; if (id === "film") on ? $("film").pause() : $("film").play().catch(() => {}); };
for (const b of document.querySelectorAll("[data-hold]")) b.addEventListener("click", () => hold(b.dataset.hold, !still.has(b.dataset.hold)));

// The pad shows one letter in every font: the same idea as the icon, one f printed from three typefaces.
const pad = $("pad"), leaf = (i) => { const f = fonts[i % fonts.length], e = el("div", `leaf ${stocks[i % stocks.length]}`), b = el("b", "", "f"); b.style.fontFamily = `"${f.name}"`; e.append(b, el("small", "", f.name)); return e; };
let page = 0, turning = false; pad.append(leaf(0));
const seen = new Set();
async function turn() {
  if (calm || turning || still.has("pad") || !seen.has(pad) || document.hidden) return; turning = true;
  const old = pad.lastElementChild, next = leaf(++page); pad.prepend(next); await document.fonts.load(`40px "${fonts[page % fonts.length].name}"`, "f").catch(() => {});
  await old.animate([{ transform: "rotateX(0)", filter: "brightness(1)" }, { transform: "rotateX(96deg)", filter: "brightness(.72)" }], { duration: 460, easing: "cubic-bezier(.77, 0, .175, 1)", fill: "forwards" }).finished; old.remove(); turning = false;
}

less.addEventListener("change", () => { calm = less.matches; if (calm) $("film").pause(); });
if (!calm) {
  setInterval(turn, 1250);
  // Each sheet is dealt once, when the place it lands in comes into view. Layout position is used because it ignores the slide itself.
  const top = (e) => { let y = 0; for (; e; e = e.offsetParent) y += e.offsetTop; return y; };
  let pieces = [...document.querySelectorAll(".slip, .card, .rows li, .shots > img, .shots > video, #bars i, .pad")];
  for (const p of pieces) p.classList.add("deal", "wait");
  const deal = () => {
    const line = scrollY + innerHeight * .94, due = pieces.filter((p) => top(p) < line); if (!due.length) return;
    pieces = pieces.filter((p) => !due.includes(p));
    due.forEach((p, i) => { p.style.setProperty("--i", Math.min(i, 8)); requestAnimationFrame(() => requestAnimationFrame(() => p.classList.remove("wait"))); setTimeout(() => p.classList.remove("deal"), 1300); });
  };
  deal(); addEventListener("scroll", deal, { passive: true }); addEventListener("resize", deal);
  // Printing and find-in-page need every piece in place.
  addEventListener("beforeprint", () => { for (const p of pieces) p.classList.remove("deal", "wait"); pieces = []; });
  new IntersectionObserver(([e]) => { e.isIntersecting ? seen.add(pad) : seen.delete(pad); }).observe(pad);
  const watch = new IntersectionObserver(([e]) => { if (!still.has("film") && !calm) e.isIntersecting ? $("film").play().catch(() => {}) : $("film").pause(); }, { threshold: .25 }); watch.observe($("film"));

  // Scrolling squeezes the variable font until it fits, unless the visitor has taken over the sliders.
  let mine = false; for (const id of ["wdth", "wght", "make"]) $(id).addEventListener("pointerdown", () => mine = true); $("wdth").addEventListener("keydown", () => mine = true); $("make").addEventListener("click", () => mine = true);
  let queued = false; const squeeze = () => { queued = false; if (mine || calm) return; const r = $("stretch").getBoundingClientRect(); if (r.bottom < 0 || r.top > innerHeight) return; const k = Math.min(1, Math.max(0, (innerHeight * .82 - r.top) / (innerHeight * .5))); $("wdth").value = 150 - 100 * k; axes(); };
  addEventListener("scroll", () => { if (!queued) { queued = true; requestAnimationFrame(squeeze); } }, { passive: true });

  // On arrival the paper is pulled in and let go, and the headline goes with it.
  const pull = 135; let last = 0, s = -.35;
  requestAnimationFrame(function run(t) {
    // A slow frame while the page loads delays the movement and never skips it.
    s += last ? Math.min((t - last) / 1000, .034) : 0; last = t;
    if (touched || calm) return calm && place(320); const r = s - .5; if (r > 1.5) return place(320);
    if (s > 0) place(320 - (r < 0 ? pull * (1 - (1 - s / .5) ** 3) : pull * Math.exp(-5 * r) * (Math.cos(9 * r) + .55 * Math.sin(9 * r))), true); requestAnimationFrame(run);
  });
}
