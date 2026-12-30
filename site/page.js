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
function wear(f) {
  dress(cast, f); cast.classList.toggle("slant", f.file === "gloock"); cast.style.fontSize = "";
  const room = cast.parentElement.clientWidth * (innerWidth > 760 ? .92 : 1), w = cast.offsetWidth, k = Math.min(1, room / w); if (k < 1) cast.style.fontSize = `${k}em`;
  const px = cast.offsetWidth; $("dim").style.width = `${px}px`; $("cast-name").textContent = `${f.name}, ${px} px`;
}
async function show(i) { at = (i + order.length) % order.length; const f = order[at], mine = at; await document.fonts.load(`${f.weight} 40px "${f.name}"`, "fonts.").catch(() => {}); if (mine === at) wear(f); }
$("next").addEventListener("click", () => { taken = true; show(at + 1); });
document.fonts.load('40px "Gloock"').then(() => wear(order[at]));
async function audition() {
  const run = [1, 2, 3, 4, 5, 0]; await Promise.all(run.map((i) => document.fonts.load(`${order[i].weight} 40px "${order[i].name}"`, "fonts.").catch(() => {}))); await wait(900);
  for (const i of run) { if (taken || less.matches) return; await show(i); await wait(560); }
}
if (!less.matches) audition();

// ---- The tester: every tile holds the same line at the same size, cut at the width you have ----
const words = $("words"), wall = $("wall"); let px = 380, size = 56, touched = false;
const cast12 = [["gloock", "ink"], ["unbounded", "hot"], ["pacifico", "cool"], ["bigshoulders", "soft"], ["jacquard", "paper"], ["bagel", "ink"], ["archivo", "cool"], ["league", "soft"], ["climate", "hot"], ["unica", "ink"], ["martianmono", "paper"], ["anybody", "soft"]];
const tiles = cast12.map(([file, colour]) => {
  const f = fonts.find((f) => f.file === file), li = el("li", colour), head = el("div"), says = el("small"), word = el("div", "word"), a = el("span"), b = el("span"), stop = el("div", "stop"); b.setAttribute("aria-hidden", "true"); stop.setAttribute("aria-hidden", "true");
  dress(a, f); dress(b, f); head.append(el("b", "", f.name), says); word.append(a, b); li.append(word, head, stop); wall.append(li); return { f, li, a, b, says, width: 0 };
});
const text = () => words.value.trim() || "Type your line", pad = () => parseFloat(getComputedStyle(tiles[0].li).paddingLeft), room = () => Math.floor(wall.clientWidth / getComputedStyle(wall).gridTemplateColumns.split(" ").length - pad() * 2);
// ---- The footer: the same line, set as wide as the page ----
const last = $("finale").firstElementChild;
function finale() {
  const s = text(), f = [fonts.find((f) => f.file === "anybody"), ...fonts].find((f) => ![...s].some(f.lacks)) ?? fonts.find((f) => f.file === "anybody"), wide = $("finale").clientWidth, tall = Math.min(innerWidth * .26, innerHeight * .4);
  dress(last, f); if (f.file === "anybody") last.style.fontWeight = 800; last.replaceChildren(...Array.from(s, (c) => f.lacks(c) ? el("i") : c)); last.style.fontStretch = "100%"; last.style.fontSize = "100px";
  const size = 100 * wide / last.offsetWidth; last.style.fontSize = `${Math.min(size, tall)}px`;
  // A short line is as tall as it may be, so it is widened, which only a variable font can do.
  if (size > tall && f.file === "anybody") for (let w = 150; w >= 100; w -= 2) { last.style.fontStretch = `${w}%`; if (last.offsetWidth <= wide) break; }
  const px = Math.round(last.offsetWidth); $("finale").nextElementSibling.firstElementChild.style.width = `${px}px`; $("finale-name").textContent = `${f.name}, ${px} px`;
}
function set() { finale(); const s = text(); for (const t of tiles) for (const e of [t.a, t.b]) e.replaceChildren(...Array.from(s, (c) => t.f.lacks(c) ? el("i") : c)); measure(); }
function measure() { for (const t of tiles) if (!t.li.hidden) t.width = Math.round(t.a.offsetWidth); judge(); }
function judge() {
  const s = [...new Set(text())], only = $("fits").checked; let fit = 0;
  for (const t of tiles) {
    if (t.li.hidden) { t.li.hidden = false; t.width = Math.round(t.a.offsetWidth); }
    const over = t.width - px, none = s.filter(t.f.lacks), ok = over <= 0 && !none.length; fit += ok; t.li.hidden = only && !ok;
    t.says.textContent = [none.length && `no ${none.join(" ")}`, over > 0 ? `${over} px too wide` : !none.length && `fits, ${t.width} px`].filter(Boolean).join(", ");
  }
  $("tally").textContent = `${fit} of ${tiles.length} fit in ${px} px`; $("none").hidden = !(only && !fit);
  $("none").textContent = tiles.some((t) => !s.some(t.f.lacks)) ? "None of these are that narrow. Make the width bigger or shorten the text." : "None of these 12 fonts has every character you typed. Try different text, or turn off “Hide what doesn’t fit”.";
}
function place(v) { px = Math.round(clamp(v, 80, room())); wall.style.setProperty("--at", `${px}px`); $("width").max = room(); $("width").value = px; $("width-n").textContent = `${px} px`; judge(); }
const scale = () => { size = +$("size").value; wall.style.setProperty("--px", `${size}px`); $("size-n").textContent = `${size} px`; };
$("width").addEventListener("input", () => { touched = true; place(+$("width").value); });
// The dashed line in any tile can be dragged. It is the same width everywhere.
wall.addEventListener("pointerdown", (e) => { const s = e.target.closest(".stop"); if (!s || e.button) return; e.preventDefault(); s.setPointerCapture(e.pointerId); touched = true; });
wall.addEventListener("pointermove", (e) => { const s = e.target.closest(".stop"); if (s?.hasPointerCapture(e.pointerId)) place(e.clientX - s.parentElement.getBoundingClientRect().left - pad()); });
$("size").addEventListener("input", () => { scale(); measure(); }); words.addEventListener("input", set);
$("fits").addEventListener("change", () => {
  if (less.matches || !document.startViewTransition) return judge();
  tiles.forEach((t, i) => t.li.style.viewTransitionName = `tile${i}`); document.startViewTransition(judge).finished.finally(() => tiles.forEach((t) => t.li.style.viewTransitionName = ""));
});
$("form").addEventListener("submit", (e) => e.preventDefault());

// ---- The desk: which picture the app window shows, and how far the variable font is squeezed ----
const articles = [...document.querySelectorAll("article")], film = $("film"), squeezed = $("squeezed"), box = $("squeeze");
// The recording is loaded whole, because it is moved by scrolling and not played.
const reel = new IntersectionObserver(async ([e]) => { if (!e.isIntersecting) return; reel.disconnect(); try { film.src = URL.createObjectURL(await (await fetch("img/squeeze.webm")).blob()); } catch { articles[1].dataset.view = "list"; } }, { rootMargin: "1200px" }); reel.observe($("app"));
// The same 48 slider positions as in the recording of the app.
const widthAt = (k) => 58 + 82 * (1 + Math.cos(k * Math.PI)) / 2;
let narrow = 58; // the widest setting that fits beside the dashed line
function learn() { squeezed.style.fontStretch = "50%"; const want = box.clientWidth; for (let w = 50; w <= 140; w += 2) { squeezed.style.fontStretch = `${w}%`; if (squeezed.offsetWidth > want) break; narrow = w; } }
function desk() {
  const h = innerHeight, mid = articles.find((a) => { const r = a.getBoundingClientRect(); return r.top <= h / 2 && r.bottom > h / 2; }); if (mid) $("palette").classList.toggle("film", mid.dataset.view === "film");
  const r = articles[1].getBoundingClientRect(); if (r.bottom < -h || r.top > h * 2) return;
  const k = less.matches ? 1 : clamp((h * .55 - r.top) / (Math.min(r.height, h) * .55), 0, 1), w = widthAt(k);
  squeezed.style.fontStretch = `${narrow + (150 - narrow) * (w - 58) / 82}%`;
  if (film.readyState > 0 && film.duration && !film.seeking) film.currentTime = clamp(k * film.duration, 0, film.duration - .03);
}
let queued = false; const tick = () => { if (!queued) { queued = true; requestAnimationFrame(() => { queued = false; desk(); }); } };
addEventListener("scroll", tick, { passive: true }); film.addEventListener("loadeddata", tick); film.addEventListener("seeked", tick, { passive: true });
$("company").append(...order.map((f) => { const s = el("span", "", "a"); dress(s, f); return s; }));

function fit() { wear(order[at]); if (!sized) { $("size").value = clamp(room() * .119, 34, 72); scale(); } place(touched ? px : room() * .9); measure(); learn(); desk(); finale(); }
let sized = false; $("size").addEventListener("input", () => sized = true); scale(); set(); fit();
let wide = innerWidth; addEventListener("resize", () => { if (innerWidth !== wide) { wide = innerWidth; fit(); } else tick(); });
let settle = 0; document.fonts.addEventListener("loadingdone", () => { clearTimeout(settle); settle = setTimeout(() => { measure(); learn(); desk(); finale(); }, 60); });

// ---- The three letters: fur ruffles, foil dents, chrome catches the light. Without a graphics card or with reduced motion the picture stays still. ----
const spot = $("letters"), photo = spot.querySelector("img"), canvas = spot.querySelector("canvas"), gl = !less.matches && canvas.getContext("webgl", { premultipliedAlpha: false, failIfMajorPerformanceCaveat: true });
if (gl) (async () => {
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
  spot.addEventListener("click", (e) => { const on = move(...local(e)); if (on < 0) return; taken = true; show(order.findIndex((f) => f.file === ["bagel", "gloock", "unbounded"][on])); if (on === 0) { cx.v += 1.1; cy.v -= .7; } if (on === 2) squash.v -= 2.2; if (on === 1) sweep.v += 40; wake(); });
  wake(); await wait(500);
  // Once, on arrival, something brushes past all three.
  const path = [[.3, .12], [.42, .06], [.62, .1], [.68, .3], [.7, .5], [.72, .62], [.8, .76], [.68, .84], [.42, .8], [.3, .86], [.12, .74], [.1, .58], [.26, .5], [.44, .6]], t0 = performance.now(), length = 2600;
  (function brush(t) { const k = clamp((t - t0) / length, 0, 1) * (path.length - 1), i = Math.min(k | 0, path.length - 2), f = k - i; if (!ghost) return; move(...[0, 1].map((n) => path[i][n] + (path[i + 1][n] - path[i][n]) * f)); if (k < path.length - 1) requestAnimationFrame(brush); else leave(); })(t0);
})().catch(() => {});
