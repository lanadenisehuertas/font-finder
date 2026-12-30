import { appWindow, compose, together } from "./window.js";
const $ = (id) => document.getElementById(id), root = document.documentElement, less = matchMedia("(prefers-reduced-motion: reduce)");
const clamp = (v, a, b) => Math.min(Math.max(v, a), b), wait = (ms) => new Promise((r) => setTimeout(r, ms));
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text) e.textContent = text; return e; };

// Characters outside these ranges are in none of the cut-down web fonts here.
const TESTED = /^[\u0020-\u007E\u00A0-\u017F\u2010-\u2026\u2030\u2039\u203A\u20A0-\u20C0\u2122\u2190\u2192\u2212]$/u;
const fonts = Object.entries(await (await fetch("fonts.json")).json()).map(([file, f]) => { const set = new Set(f.lacks); return { file, name: f.name, weight: { anybody: 700, archivo: 700, unbounded: 800 }[file] ?? 400, lacks: (c) => set.has(c) || !TESTED.test(c) }; });
for (const f of fonts) if (!["archivo", "anybody", "gloock", "martianmono"].includes(f.file)) document.fonts.add(new FontFace(f.name, `url(fonts/${f.file}.woff2)`, { display: "swap" }));
const dress = (e, f) => { e.style.fontFamily = `"${f.name}"`; e.style.fontWeight = f.weight; };

// ---- The headline: one word, tried in a few fonts ----
const cast = $("cast"), order = ["gloock", "pacifico", "bigshoulders", "unbounded", "jacquard", "bagel", "anybody", "league", "climate", "archivo", "unica", "martianmono"].map((n) => fonts.find((f) => f.file === n));
let at = 0, taken = false;
const wear = (f) => { together(wearing(f)); mark(f.file); };
function* wearing(f) {
  dress(cast, f); cast.classList.toggle("slant", f.file === "gloock"); cast.style.fontSize = ""; $("cast-name").textContent = f.name;
  yield; const room = cast.parentElement.clientWidth * (innerWidth > 760 ? .92 : 1), k = Math.min(1, room / cast.offsetWidth);
  yield; if (k < 1) cast.style.fontSize = `${k}em`;
}
async function show(i) { at = (i + order.length) % order.length; const f = order[at], mine = at; await document.fonts.load(`${f.weight} 40px "${f.name}"`, "fonts.").catch(() => {}); if (mine === at) wear(f); }
$("next").addEventListener("click", () => act.pick(order[(at + 1) % order.length].file));
// ---- The tester: every tile holds the same line at the same size, cut at the width you have ----
const words = $("words"), wall = $("wall"); let px = 380, size = 56, touched = false, inset = 28, widest = 380, stale = true;
const cast12 = [["gloock", "ink"], ["unbounded", "hot"], ["pacifico", "cool"], ["bigshoulders", "soft"], ["jacquard", "paper"], ["bagel", "ink"], ["archivo", "cool"], ["league", "soft"], ["climate", "hot"], ["unica", "ink"], ["martianmono", "paper"], ["anybody", "soft"]];
const tiles = cast12.map(([file, colour]) => {
  const f = fonts.find((f) => f.file === file), li = el("li", colour), head = el("div"), says = el("small"), name = el("button", "name", f.name), word = el("div", "word"), a = el("span"), b = el("span"), stop = el("div", "stop"); b.setAttribute("aria-hidden", "true"); stop.setAttribute("aria-hidden", "true");
  dress(a, f); dress(b, f); name.type = "button"; name.addEventListener("click", () => act.pick(f.file)); head.append(name, says); word.append(a, b); li.append(word, head, stop); wall.append(li); return { f, li, a, b, says, name, width: 0 };
});
const text = () => words.value.trim() || "Type your line", gauge = () => { inset = parseFloat(getComputedStyle(tiles[0].li).paddingLeft); widest = Math.floor(wall.clientWidth / getComputedStyle(wall).gridTemplateColumns.split(" ").length - inset * 2); };
// ---- The footer: the same line, set as wide as the page ----
const last = $("finale").firstElementChild;
function* finale() {
  const s = text(), f = state.chosen ? named(state.pick) : [named("anybody"), ...fonts].find((f) => ![...s].some(f.lacks)) ?? named("anybody");
  dress(last, f); if (f.file === "anybody") last.style.fontWeight = 800; compose(last, f, s); last.style.fontStretch = "100%"; last.style.fontSize = "100px";
  yield; const wide = $("finale").clientWidth, tall = Math.min(innerWidth * .26, innerHeight * .4), plain = last.offsetWidth, size = 100 * wide / plain;
  yield; last.style.fontSize = `${Math.min(size, tall)}px`;
  // A short line is as tall as it may be, so it is widened, which only a variable font can do.
  if (size > tall && f.file === "anybody") {
    last.style.fontStretch = "150%"; yield; const from = plain * tall / 100, to = last.offsetWidth;
    yield; if (to > wide) last.style.fontStretch = `${Math.floor(100 + 50 * (wide - from) / (to - from))}%`;
  }
  yield; const px = Math.round(last.offsetWidth); yield; $("finale").nextElementSibling.firstElementChild.style.width = `${px}px`; $("finale-name").textContent = `${f.name}, ${px} px`;
}
const everywhere = () => [finale(), sign(), ...windows.map((w) => w.steps())];
function set() { state.line = words.value; stale = true; const s = text(); for (const t of tiles) { compose(t.a, t.f, s); compose(t.b, t.f, s); } together(...everywhere(), measure()); }
function* measure() { for (const t of tiles) t.li.hidden = false; yield; for (const t of tiles) t.width = Math.round(t.a.offsetWidth); stale = false; yield; judge(); }
function judge() {
  const s = [...new Set(text())], only = $("fits").checked; let fit = 0;
  for (const t of tiles) {
    const over = t.width - px, none = s.filter(t.f.lacks), ok = over <= 0 && !none.length; fit += ok; t.li.hidden = only && !ok;
    t.says.textContent = [none.length && `no ${none.join(" ")}`, over > 0 ? `${over} px too wide` : !none.length && `fits, ${t.width} px`].filter(Boolean).join(", ");
  }
  $("tally").textContent = `${fit} of ${tiles.length} fit in ${px} px`; $("none").hidden = !(only && !fit);
  $("none").textContent = tiles.some((t) => !s.some(t.f.lacks)) ? "None of these are that narrow. Make the width bigger or shorten the text." : "None of these 12 fonts has every character you typed. Try different text, or turn off “Hide what doesn’t fit”.";
}
function place(v) { px = Math.round(clamp(v, 80, widest)); wall.style.setProperty("--at", `${px}px`); $("width").max = widest; $("width").value = px; $("width-n").textContent = `${px} px`; if (!stale) judge(); }
const scale = () => { size = +$("size").value; wall.style.setProperty("--px", `${size}px`); $("size-n").textContent = `${size} px`; };
$("width").addEventListener("input", () => { touched = true; place(+$("width").value); });
// The dashed line in any tile can be dragged. It is the same width everywhere.
wall.addEventListener("pointerdown", (e) => { const s = e.target.closest(".stop"); if (!s || e.button) return; e.preventDefault(); s.setPointerCapture(e.pointerId); touched = true; });
wall.addEventListener("pointermove", (e) => { const s = e.target.closest(".stop"); if (s?.hasPointerCapture(e.pointerId)) place(e.clientX - s.parentElement.getBoundingClientRect().left - inset); });
$("size").addEventListener("input", () => { scale(); together(measure()); }); words.addEventListener("input", set);
$("fits").addEventListener("change", () => {
  if (less.matches || !document.startViewTransition) return judge();
  tiles.forEach((t, i) => t.li.style.viewTransitionName = `tile${i}`); document.startViewTransition(judge).finished.finally(() => tiles.forEach((t) => t.li.style.viewTransitionName = ""));
});
$("form").addEventListener("submit", (e) => e.preventDefault());

// ---- What the visitor can change. Both app windows, the headline, the sign and the footer follow it. ----
const state = { line: words.value, pick: "gloock", chosen: false, short: new Set(), shortOnly: false, gone: new Set(), fresh: [], wdth: 150, wght: 800, tuned: false, open: true, small: false, loads: 0 };
const named = (file) => fonts.find((f) => f.file === file), windows = [], refresh = () => together(...windows.map((w) => w.steps()));
function mark(file) { if (state.pick === file) return; state.pick = file; refresh(); windows.forEach((w) => w.reveal()); }
const act = {
  refresh, calm: () => less.matches,
  line(s) { words.value = state.line = s; set(); },
  pick(file) { taken = true; state.chosen = true; mark(file); show(order.findIndex((f) => f.file === file)); together(sign(), finale()); for (const t of tiles) t.name.setAttribute("aria-pressed", t.f.file === file); },
  shortlist(file) { state.short.has(file) ? state.short.delete(file) : state.short.add(file); if (!state.short.size) state.shortOnly = false; refresh(); },
  tune(v) { Object.assign(state, v); state.tuned = true; together(squash(), ...windows.map((w) => w.steps()), ...(state.chosen && state.pick === "anybody" ? [sign()] : [])); },
  toggle(open = !state.open) { state.open = open; refresh(); },
};
const opening = appWindow($("opening"), { fonts, state, act, within: document.querySelector(".hero") }), desktop = appWindow($("palette"), { fonts, state, act, within: document.querySelector(".pin") }); windows.push(opening, desktop); root.classList.add("live");
$("keys").addEventListener("click", () => act.toggle());
addEventListener("keydown", (e) => { if (e.ctrlKey && e.altKey && e.shiftKey && e.code === "KeyF") { e.preventDefault(); act.toggle(); } });

// On a phone the download is no use, so the link goes to the PC instead.
for (const b of document.querySelectorAll(".send")) b.addEventListener("click", async () => {
  const url = document.querySelector("link[rel=canonical]").href; if (navigator.share) return navigator.share({ title: "Font Finder", url }).catch(() => {});
  b.textContent = await navigator.clipboard.writeText(url).then(() => "Link copied", () => new URL(url).host);
});

// Something that is dragged sideways and also answers to the arrow keys.
function dragged(e, { start, by, step }) {
  let from = 0, base = 0; e.addEventListener("pointerdown", (p) => { if (p.button) return; p.preventDefault(); e.focus({ preventScroll: true }); from = p.clientX; base = start(); e.setPointerCapture(p.pointerId); });
  e.addEventListener("pointermove", (p) => { if (e.hasPointerCapture(p.pointerId)) by(base, p.clientX - from); });
  e.addEventListener("keydown", (k) => { const d = { ArrowRight: 1, ArrowUp: 1, ArrowLeft: -1, ArrowDown: -1 }[k.key]; if (d) { k.preventDefault(); step(d); } });
}
// The sign: the line in the picked font, as large as fits, or smaller when its corner is dragged
let share = 1, full = 0;
function* sign() {
  const e = $("sign-text"), f = state.chosen ? named(state.pick) : named("gloock"), s = text(), box = $("sign"); dress(e, f); const tuned = f.file === "anybody" && state.tuned; e.style.fontStretch = tuned ? `${state.wdth}%` : ""; if (tuned) e.style.fontWeight = state.wght;
  compose(e, f, s); e.style.fontSize = "100px"; yield; full = Math.min((box.clientWidth - 8) / e.offsetWidth * 100, innerHeight * .2, 150); yield; e.style.fontSize = `${full * share}px`; $("grab").setAttribute("aria-valuenow", Math.round(share * 100));
}
const resize = (v) => { share = clamp(v, .4, 1); together(sign()); };
dragged($("grab"), { start: () => $("sign-text").offsetWidth, by: (w, dx) => resize(share * (w + dx) / $("sign-text").offsetWidth), step: (d) => resize(share + d * .05) });

// The price: squeezed by scrolling until someone takes hold of it
const articles = [...document.querySelectorAll("article")], squeezed = $("squeezed"), box = $("squeeze"); let narrow = 58, travel = 1, view = "";
function* squash() {
  squeezed.style.fontStretch = `${state.wdth}%`; squeezed.style.fontWeight = state.wght; squeezed.setAttribute("aria-valuenow", Math.round(state.wdth));
  yield; const spare = Math.round(box.clientWidth - squeezed.offsetWidth); yield; $("squeeze-says").textContent = `Width ${Math.round(state.wdth)}: ${spare < 0 ? `${-spare} px too wide` : "it fits"}`;
}
// The width of the word at the ends and the middle of its range says how it grows in between.
function* learn() {
  const at = []; for (const w of [50, 100, 150]) { squeezed.style.fontStretch = `${w}%`; yield; at.push(squeezed.offsetWidth); yield; }
  const [a, b, c] = at, have = box.clientWidth; travel = (c - a) / 100; narrow = Math.floor(clamp(have <= b ? 50 + 50 * (have - a) / (b - a) : 100 + 50 * (have - b) / (c - b), 50, 140)); yield* squash();
}
const stretch = (w) => act.tune({ wdth: clamp(w, 50, 150) });
dragged(squeezed, { start: () => state.wdth, by: (w, dx) => stretch(w + dx / travel), step: (d) => stretch(state.wdth + d * 4) });
function desk() {
  const h = innerHeight, mid = articles.find((a) => { const r = a.getBoundingClientRect(); return r.top <= h / 2 && r.bottom > h / 2; }); if (mid && view !== mid.dataset.view) desktop.show(view = mid.dataset.view);
  const r = articles[1].getBoundingClientRect(); if (state.tuned || r.bottom < -h || r.top > h * 2) return;
  const k = less.matches ? 1 : clamp((h * .55 - r.top) / (Math.min(r.height, h) * .55), 0, 1), w = Math.round(narrow + (150 - narrow) * (1 + Math.cos(k * Math.PI)) / 2); if (w === state.wdth) return;
  state.wdth = w; together(squash(), desktop.steps());
}
let queued = false; const tick = () => { if (!queued) { queued = true; requestAnimationFrame(() => { queued = false; desk(); }); } }; addEventListener("scroll", tick, { passive: true });

// The letters: each one is a font that can be removed and installed again
$("company").append(...order.map((f) => {
  const b = el("button", "", "a"); b.type = "button"; dress(b, f); const say = () => { const on = !state.gone.has(f.file); b.setAttribute("aria-pressed", on); b.setAttribute("aria-label", `${f.name}, ${on ? "installed" : "removed"}`); b.title = `${on ? "Remove" : "Install"} ${f.name}`; }; say();
  b.addEventListener("click", () => { if (state.gone.delete(f.file)) state.fresh = [...state.fresh.filter((n) => n !== f.file), f.file]; else { state.gone.add(f.file); state.fresh = state.fresh.filter((n) => n !== f.file); } say(); refresh(); if (state.fresh.includes(f.file)) desktop.top(); }); return b;
}));

function room() { gauge(); if (!sized) { $("size").value = clamp(widest * .119, 34, 72); scale(); } stale = true; place(touched ? px : widest * .9); }
function fit() { room(); together(wearing(order[at]), measure(), learn(), ...everywhere()); desk(); }
let sized = false; $("size").addEventListener("input", () => sized = true); scale(); for (const t of tiles) for (const e of [t.a, t.b]) compose(e, t.f, text()); room();
// What is on the first screen comes first. The rest follows in small steps, so taps and scrolling get through in between.
for (const jobs of [() => [wearing(order[at]), opening.steps()], () => [measure()], () => [desktop.steps(), sign()], () => [learn(), finale()]]) { together(...jobs()); await wait(0); } desk();
let wide = innerWidth; addEventListener("resize", () => { if (innerWidth !== wide) { wide = innerWidth; windows.forEach((w) => w.home()); fit(); } else tick(); });
let settle = 0; document.fonts.addEventListener("loadingdone", () => { clearTimeout(settle); settle = setTimeout(() => { state.loads++; together(wearing(order[at]), measure(), learn(), ...everywhere()); desk(); }, 60); });

const loaded = new Promise((r) => document.readyState === "complete" ? r() : addEventListener("load", r));
async function audition() {
  await loaded;
  const run = [1, 2, 3, 4, 5, 0]; await Promise.all(run.map((i) => document.fonts.load(`${order[i].weight} 40px "${order[i].name}"`, "fonts.").catch(() => {}))); await wait(900);
  for (const i of run) { if (taken || less.matches) return; await show(i); await wait(560); }
}
if (!less.matches) audition();

// ---- The three letters: fur ruffles, foil dents, chrome catches the light. Without a graphics card or with reduced motion the picture stays still. ----
const spot = $("letters"), photo = spot.querySelector("img"), canvas = spot.querySelector("canvas");
// It starts when the page has loaded and the letters come into view.
if (!less.matches) (async () => {
  await loaded; await new Promise((r) => new IntersectionObserver((e, o) => { if (e.some((x) => x.isIntersecting)) { o.disconnect(); r(); } }, { rootMargin: "200px" }).observe(spot));
  await new Promise((r) => (window.requestIdleCallback ?? setTimeout)(r)); const gl = canvas.getContext("webgl", { premultipliedAlpha: false, failIfMajorPerformanceCaveat: true }); if (!gl) return;
  const map = new Image(); map.src = "img/letters-map.png"; await Promise.all([photo.decode(), map.decode()]);
  const make = (type, src) => { const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s); return s; }, prog = gl.createProgram();
  gl.attachShader(prog, make(gl.VERTEX_SHADER, "attribute vec2 a; varying vec2 v; void main() { v = a * .5 + .5; gl_Position = vec4(a, 0., 1.); }"));
  gl.attachShader(prog, make(gl.FRAGMENT_SHADER, `precision highp float; varying vec2 v; uniform sampler2D pic, map; uniform vec2 p, comb; uniform float dent, squash, shine, sweep;
    void main() {
      vec3 k = texture2D(map, v).rgb; vec2 q = v - p; float r = dot(q, q); vec2 o = vec2(0.);
      float strand = sin(v.x * 260. + sin(v.y * 70.) * 3.) * sin(v.y * 190. + sin(v.x * 60.) * 3.);
      o += k.r * comb * exp(-r * 34.) * (.85 + .22 * strand);
      o -= k.b * dent * q * exp(-r * 42.);
      o += k.b * squash * vec2((v.x - .73) * -.55, v.y - .06);
      vec3 c = texture2D(pic, v - o).rgb; float l = dot(c, vec3(.3, .5, .2));
      float band = sin(l * 7. + sweep + (v.y - v.x) * 5.) ;
      c += k.g * shine * (band * .2 + .03) * smoothstep(0., .25, l);
      gl_FragColor = vec4(c, 1.);
    }`));
  gl.linkProgram(prog); if (!gl.getProgramParameter(prog, gl.LINK_STATUS)) return; gl.useProgram(prog);
  gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW); gl.enableVertexAttribArray(0); gl.bindAttribLocation(prog, 0, "a"); gl.vertexAttribPointer(gl.getAttribLocation(prog, "a"), 2, gl.FLOAT, false, 0, 0);
  gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, true); gl.pixelStorei(gl.UNPACK_COLORSPACE_CONVERSION_WEBGL, gl.NONE);
  [photo, map].forEach((im, i) => { gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, gl.createTexture()); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB, gl.RGB, gl.UNSIGNED_BYTE, im); for (const [n, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, n, v); });
  const u = Object.fromEntries(["pic", "map", "p", "comb", "dent", "squash", "shine", "sweep"].map((n) => [n, gl.getUniformLocation(prog, n)])); gl.uniform1i(u.pic, 0); gl.uniform1i(u.map, 1);
  const flat = el("canvas"); flat.width = flat.height = 128; const g = flat.getContext("2d", { willReadFrequently: true }); g.drawImage(map, 0, 0, 128, 128); const data = g.getImageData(0, 0, 128, 128).data;
  const over = (x, y) => { const i = (clamp(y * 128 | 0, 0, 127) * 128 + clamp(x * 128 | 0, 0, 127)) * 4, c = [data[i], data[i + 1], data[i + 2]], m = Math.max(...c); return m < 110 ? -1 : c.indexOf(m); };

  // Each value is a spring: it follows its target and overshoots a little, so letting go looks like letting go.
  const spring = (k, c) => ({ x: 0, v: 0, to: 0, step(dt) { this.v += ((this.to - this.x) * k - this.v * c) * dt; this.x += this.v * dt; return Math.abs(this.v) + Math.abs(this.to - this.x); } });
  const cx = spring(90, 8), cy = spring(90, 8), dent = spring(170, 11), squash = spring(210, 8), shine = spring(40, 12), sweep = spring(30, 10); let mx = .5, my = .5, last = 0, live = false, slow = 0, off = false;
  const draw = (t) => {
    // On a machine that can't keep up, the still picture comes back.
    slow = t - last > 70 ? slow + 1 : 0; if (slow > 5) { off = true; spot.classList.remove("on"); return; }
    const dt = clamp((t - last) / 1000, .001, .033); last = t; let e = 0; for (let i = 0; i < 2; i++) { e = 0; for (const s of [cx, cy, dent, squash, shine, sweep]) e += s.step(dt / 2); } cx.to *= .86; cy.to *= .86;
    const d = Math.round(spot.clientWidth * Math.min(devicePixelRatio || 1, 2)); if (canvas.width !== d) { canvas.width = canvas.height = d; gl.viewport(0, 0, d, d); }
    gl.uniform2f(u.p, mx, 1 - my); gl.uniform2f(u.comb, cx.x, -cy.x); gl.uniform1f(u.dent, dent.x); gl.uniform1f(u.squash, squash.x); gl.uniform1f(u.shine, shine.x); gl.uniform1f(u.sweep, sweep.x); gl.drawArrays(gl.TRIANGLES, 0, 3); spot.classList.add("on");
    if (e > .002) requestAnimationFrame(draw); else live = false;
  };
  const wake = () => { if (!live && !off) { live = true; last = performance.now(); requestAnimationFrame(draw); } };
  function move(x, y) {
    const on = over(x, y); if (on === 0) { cx.to = clamp(cx.to + (x - mx) * 1.5, -.07, .07); cy.to = clamp(cy.to + (y - my) * 1.5, -.07, .07); }
    dent.to = on === 2 ? .55 : 0; shine.to = on === 1 ? 1 : 0; sweep.to = (x + y) * 14; mx = x; my = y; wake(); return on;
  }
  const local = (e) => { const r = spot.getBoundingClientRect(); return [(e.clientX - r.left) / r.width, (e.clientY - r.top) / r.height]; }, leave = () => { dent.to = shine.to = 0; wake(); };
  let ghost = true;
  spot.addEventListener("pointermove", (e) => { ghost = false; spot.style.cursor = move(...local(e)) < 0 ? "" : "pointer"; }); spot.addEventListener("pointerleave", leave);
  // A click also puts a font of that character in the headline.
  spot.addEventListener("click", (e) => { const on = move(...local(e)); if (on < 0) return; act.pick(["bagel", "gloock", "unbounded"][on]); if (on === 0) { cx.v += 1.1; cy.v -= .7; } if (on === 2) squash.v -= 2.2; if (on === 1) sweep.v += 40; wake(); });
  wake(); await wait(500);
  // Once, on arrival, something brushes past all three.
  const path = [[.3, .12], [.42, .06], [.62, .1], [.68, .3], [.7, .5], [.72, .62], [.8, .76], [.68, .84], [.42, .8], [.3, .86], [.12, .74], [.1, .58], [.26, .5], [.44, .6]], t0 = performance.now(), length = 2600;
  (function brush(t) { const k = clamp((t - t0) / length, 0, 1) * (path.length - 1), i = Math.min(k | 0, path.length - 2), f = k - i; if (!ghost) return; move(...[0, 1].map((n) => path[i][n] + (path[i + 1][n] - path[i][n]) * f)); if (k < path.length - 1) requestAnimationFrame(brush); else leave(); })(t0);
})().catch(() => {});
