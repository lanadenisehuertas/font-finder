// A working sample of the app window, with the fonts of this page in place of the ones on a PC.
const el = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text) e.textContent = text; return e; };
// Reading a size makes the browser lay the page out. Each job is a generator that yields between writing and reading,
// so jobs run side by side share one layout for each step instead of asking for one each.
export const together = (...jobs) => { while (jobs.length) jobs = jobs.filter((j) => !j.next().done); };
// Puts a line into an element, with a dashed box for each character the font lacks. Says whether anything changed.
export function compose(e, f, s) {
  const key = `${f.file} ${s}`; if (e.holds === key) return false; e.holds = key;
  const parts = []; let run = ""; for (const c of s) { if (f.lacks(c)) { if (run) parts.push(run); run = ""; parts.push(el("i")); } else run += c; } if (run) parts.push(run);
  e.replaceChildren(...parts); return true;
}
const icon = (d) => `<svg viewBox="0 0 16 16" aria-hidden="true"><path d="${d}"/></svg>`;
const ICONS = { back: icon("M10 3 5 8l5 5"), small: icon("M3 8h10"), close: icon("M4 4l8 8M12 4l-8 8"), add: icon("M8 3v10M3 8h10"), added: icon("M3 8.5 6.5 12 13 4.5") };
const SAMPLES = ["Café Luna, ₱250", "Grand opening", "Señor Niño", "SALE 50% off", "Open till late"];
const STYLES = [["Thin", 100], ["ExtraLight", 200], ["Light", 300], ["Regular", 400], ["Medium", 500], ["SemiBold", 600], ["Bold", 700], ["ExtraBold", 800], ["Black", 900]];
const button = (cls, label, html) => { const b = el("button", cls); b.type = "button"; if (html) { b.innerHTML = html; b.setAttribute("aria-label", label); b.title = label; } else b.textContent = label; return b; };
const slider = (label, min, max) => { const l = el("label", "slide"), i = el("input"), o = el("output"); i.type = "range"; i.min = min; i.max = max; i.setAttribute("aria-label", label); l.append(el("span", "", label), i, o); return { l, i, o }; };

/** state is shared by every window on the page. act holds what the page does when something changes. */
export function appWindow(host, { fonts, state, act, within }) {
  const app = el("div", "app"); app.setAttribute("role", "group"); app.setAttribute("aria-label", "Font Finder, a working sample");
  let size = 32, width = 0, query = "", only = false, view = "list", x = 0, y = 0;

  // Title bar
  const bar = el("div", "bar"), back = button("tool", "Back to the list", ICONS.back), title = button("grip", "Font Finder"), small = button("tool", "Minimise", ICONS.small), close = button("tool", "Close", ICONS.close);
  title.title = "Drag to move the window, or use the arrow keys"; bar.append(back, title, small, close);
  // The line, its size and the width it has
  const body = el("div", "body"), top = el("div", "top"), line = el("input", "line"), lineLabel = el("label", "", "Preview text"), samples = button("", "Samples"), sizer = slider("Size", 14, 60);
  line.maxLength = 40; line.spellcheck = false; line.autocomplete = "off"; line.setAttribute("aria-label", "Preview text"); const row = el("div", "between"); row.append(lineLabel, samples); top.append(row, line, sizer.l);
  const ruler = el("div", "ruler"), mark = el("output"), wide = el("input"); wide.type = "range"; wide.min = 0; wide.setAttribute("aria-label", "Width the text has"); ruler.append(mark, wide);
  // List
  const list = el("div", "pane list"), find = el("input", "find"), count = el("span", "count"), chips = el("div", "chips"), supports = button("chip", "Supports my text"), reset = button("", "Reset"), ul = el("ul"), empty = el("p", "empty"), foot = button("foot", "Shortlist is empty");
  find.type = "search"; find.placeholder = "Find a font"; find.setAttribute("aria-label", "Find a font"); const head = el("div", "between"); head.append(find, count); chips.append(supports, reset); const scroller = el("div", "scroll"); scroller.append(ul, empty); list.append(head, chips, scroller);
  const rows = fonts.map((f) => {
    const li = el("li"), pick = button("row", ""), name = el("b", "", f.name), word = el("span", "sample"), a = el("span"), b = el("span"), says = el("small"), add = button("tool add", `Add ${f.name} to the shortlist`, ICONS.add), tune = f.file === "anybody" && button("tune", "Sliders");
    b.setAttribute("aria-hidden", "true"); word.append(a, b); pick.append(name, word, says); li.append(pick, add); if (tune) { li.append(tune); tune.addEventListener("click", () => { act.pick(f.file); show("detail"); }); }
    pick.addEventListener("click", () => act.pick(f.file)); add.addEventListener("click", () => act.shortlist(f.file));
    return { f, li, pick, name, a, b, says, add };
  });
  // One variable font, opened
  const detail = el("div", "pane detail"), big = el("div", "sample big"), bigA = el("span"), bigB = el("span"), verdict = el("p", "verdict"), w = slider("Width", 50, 150), g = slider("Weight", 100, 900), names = el("div", "chips"), undo = button("", "Reset both");
  bigB.setAttribute("aria-hidden", "true"); big.append(bigA, bigB); const styles = STYLES.map(([n, v]) => { const s = button("chip", n); s.addEventListener("click", () => act.tune({ wght: v })); names.append(s); return [s, v]; }); detail.append(big, verdict, w.l, g.l, names, undo);
  body.append(top, ruler, list, detail, foot); app.append(bar, body);
  const again = button("button again", "Show Font Finder"); host.replaceChildren(app, again);

  let seen = 0; const variable = fonts.find((f) => f.file === "anybody"), room = () => host.clientWidth - 32; let inner = room();
  new ResizeObserver(() => { const r = room(); if (r !== inner) { inner = r; update(); } }).observe(host);
  const looks = (f) => { const tuned = f === variable && (state.tuned || view === "detail"); return [tuned ? state.wght : f.weight, tuned ? `${state.wdth}%` : ""]; };
  // Returns true when the width has to be measured again.
  const fill = (e, f, s) => { const [weight, stretch] = looks(f), look = `${weight} ${stretch} ${size} ${state.loads}`, moved = e.look !== look; if (moved) { e.look = look; e.style.fontFamily = `"${f.name}"`; e.style.fontWeight = weight; e.style.fontStretch = stretch; } return compose(e, f, s) || moved; };
  const says = (e, v) => { e.textContent = v.text; e.classList.toggle("bad", !!v.bad); };
  const verdictOn = (f, px, s) => { const none = [...new Set(s)].filter(f.lacks), over = px - width; return { bad: none.length || over > 0, text: [none.length && `${none.join(" ")} missing`, over > 0 ? `${over} px too wide` : `${none.length ? "" : "Fits, "}${px} px`].filter(Boolean).join(", ") }; };

  function show(v) { if (view === v) return; view = v; scroller.scrollTop = 0; update(); }
  const update = () => together(steps());
  function* steps() {
    if (inner <= 0) return; if (!width) { width = Math.round(inner * .9); if (inner < 320) size = 27; }
    width = Math.min(width, inner); const s = state.line || "Type your line", detailed = view === "detail";
    app.classList.toggle("min", state.small); app.hidden = !state.open; again.hidden = state.open; host.classList.toggle("shut", !state.open);
    small.setAttribute("aria-expanded", !state.small); back.hidden = !detailed; title.textContent = detailed ? "Anybody" : "Font Finder"; list.hidden = detailed; detail.hidden = !detailed;
    if (document.activeElement !== line) line.value = state.line;
    app.style.setProperty("--size", `${size}px`); app.style.setProperty("--at", `${width}px`); sizer.i.value = size; sizer.o.textContent = `${size} px`; wide.max = inner; wide.value = width; mark.textContent = width; wide.setAttribute("aria-valuetext", `${width} px`);
    if (!state.open || state.small) return;
    if (detailed) {
      const stale = fill(bigA, variable, s); fill(bigB, variable, s);
      w.i.value = state.wdth; w.o.textContent = Math.round(state.wdth); g.i.value = state.wght; g.o.textContent = state.wght; for (const [b, v] of styles) b.setAttribute("aria-pressed", v === +state.wght);
      if (stale || !seen) { yield; seen = Math.round(bigA.offsetWidth); yield; } says(verdict, verdictOn(variable, seen, s));
    } else {
      const has = (f) => ![...s].some(f.lacks), here = fonts.filter((f) => !state.gone.has(f.file)); const shown = [];
      supports.textContent = `Supports my text ${here.filter(has).length}`; supports.setAttribute("aria-pressed", only); reset.hidden = !(only || query || state.shortOnly); count.textContent = `${here.length} ${here.length === 1 ? "font" : "fonts"}`;
      const order = [...rows].sort((p, q) => state.fresh.indexOf(q.f.file) - state.fresh.indexOf(p.f.file) || p.f.name.localeCompare(q.f.name)); if (order.some((r, i) => ul.children[i] !== r.li)) ul.append(...order.map((r) => r.li));
      for (const r of rows) {
        const on = !state.gone.has(r.f.file) && r.f.name.toLowerCase().includes(query.trim().toLowerCase()) && (!only || has(r.f)) && (!state.shortOnly || state.short.has(r.f.file)); r.li.hidden = !on; if (!on) continue; shown.push(r);
        if (fill(r.a, r.f, s)) r.width = 0; fill(r.b, r.f, s); r.li.classList.toggle("new", state.fresh.includes(r.f.file));
        r.pick.setAttribute("aria-pressed", state.pick === r.f.file); const kept = state.short.has(r.f.file); if (r.kept !== kept) { r.kept = kept; r.add.innerHTML = kept ? ICONS.added : ICONS.add; r.add.setAttribute("aria-pressed", kept); r.add.title = kept ? "Remove from the shortlist" : "Add to the shortlist"; }
      }
      if (shown.some((r) => !r.width)) { yield; for (const r of shown) r.width ||= Math.round(r.a.offsetWidth); yield; } for (const r of shown) says(r.says, verdictOn(r.f, r.width, s));
      empty.hidden = shown.length > 0; empty.textContent = !here.length ? "No fonts are installed." : state.shortOnly && !state.short.size ? "The shortlist is empty. Press + next to a font." : "No font matches. Press Reset to see them all.";
    }
    foot.textContent = state.short.size ? `${state.short.size} on the shortlist. ${state.shortOnly ? "Show all" : "Show them"}` : "Shortlist is empty"; foot.disabled = !state.short.size && !state.shortOnly;
  }
  // Keeps the picked font in sight without moving the page.
  function reveal() { const r = rows.find((r) => r.f.file === state.pick); if (!r || r.li.hidden || view !== "list") return; const a = r.li.offsetTop - ul.offsetTop, h = scroller.clientHeight; if (a < scroller.scrollTop || a + r.li.offsetHeight > scroller.scrollTop + h) scroller.scrollTo({ top: a, behavior: act.calm() ? "auto" : "smooth" }); }

  line.addEventListener("input", () => act.line(line.value)); samples.addEventListener("click", () => act.line(SAMPLES[(SAMPLES.indexOf(state.line) + 1) % SAMPLES.length]));
  sizer.i.addEventListener("input", () => { size = +sizer.i.value; update(); }); wide.addEventListener("input", () => { width = Math.max(60, +wide.value); update(); });
  find.addEventListener("input", () => { query = find.value; update(); }); supports.addEventListener("click", () => { only = !only; update(); });
  reset.addEventListener("click", () => { only = false; query = find.value = ""; state.shortOnly = false; act.refresh(); find.focus({ preventScroll: true }); });
  foot.addEventListener("click", () => { state.shortOnly = !state.shortOnly && state.short.size > 0; view = "list"; act.refresh(); });
  w.i.addEventListener("input", () => act.tune({ wdth: +w.i.value })); g.i.addEventListener("input", () => act.tune({ wght: +g.i.value })); undo.addEventListener("click", () => act.tune({ wdth: 100, wght: 800 }));
  back.addEventListener("click", () => { show("list"); reveal(); title.focus({ preventScroll: true }); });
  small.addEventListener("click", () => { state.small = !state.small; act.refresh(); });
  close.addEventListener("click", () => { act.toggle(false); again.focus({ preventScroll: true }); }); again.addEventListener("click", () => { act.toggle(true); title.focus({ preventScroll: true }); });

  // Moving it. It stays inside the part of the page it belongs to.
  function move(nx, ny) { const a = host.getBoundingClientRect(), b = within.getBoundingClientRect(), left = a.left - x, topAt = a.top - y, h = Math.min(app.offsetHeight, 90); x = Math.min(Math.max(nx, b.left + 8 - left), b.right - 8 - a.width - left); y = Math.min(Math.max(ny, b.top + 8 - topAt), b.bottom - h - topAt); host.style.translate = `${x}px ${y}px`; }
  let grab = null; const roomy = () => innerWidth > 760;
  bar.addEventListener("pointerdown", (e) => { if (e.button || e.target.closest(".tool") || !roomy()) return; grab = { x: e.clientX - x, y: e.clientY - y }; bar.setPointerCapture(e.pointerId); app.classList.add("held"); });
  bar.addEventListener("pointermove", (e) => { if (grab) move(e.clientX - grab.x, e.clientY - grab.y); });
  for (const n of ["pointerup", "pointercancel"]) bar.addEventListener(n, () => { grab = null; app.classList.remove("held"); });
  title.addEventListener("keydown", (e) => { const d = { ArrowLeft: [-16, 0], ArrowRight: [16, 0], ArrowUp: [0, -16], ArrowDown: [0, 16] }[e.key]; if (d && roomy()) { e.preventDefault(); move(x + d[0], y + d[1]); } });
  return { update, steps, show, reveal, top() { scroller.scrollTop = 0; }, home() { x = y = 0; host.style.translate = ""; } };
}
