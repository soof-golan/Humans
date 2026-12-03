// Common Thread: the lines of the kiezburn palette. palettes/kiezburn.css styles the pages and
// holds every colour and stroke width. This file only draws, on the markup it finds by selector
// and on the data-thread hooks that views carry (docs/features/global/deployment-palette.md).
//
// A thread is a baseline with features on it: loops, bows, tangles and knot drawings. Each feature
// has an amount on a spring: 0 is a straight line, 1 is the full shape. Amounts, positions and
// drawn lengths all move on springs kept by key, so a redraw after a resize, a tab change or a
// swapped table row carries on from where the line was. Tying and untying are the same motion in
// reverse. Nothing runs while every spring is at rest and every wave has died out.
(() => {
    'use strict';

    // The stylesheet marks the body it restyles. A layout that keeps the default look gets no threads.
    if (!getComputedStyle(document.body).getPropertyValue('--thread-draw').trim()) return;

    const NS = 'http://www.w3.org/2000/svg';
    const TAU = Math.PI * 2;
    const still = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const springs = new Map();
    const drawn = new WeakMap();
    let threads = [];
    let frame = 0;
    let last = 0;

    // Each shape gives the push along and across the baseline at turn t, from 0 to TAU, of a feature
    // of size D. A shape that swells from its ends meets the straight line without a kink.
    const swell = t => Math.sin(t / 2) ** 2;
    const SHAPES = {
        loop: (t, f) => [f.D * Math.sin(t), f.D * (1 - Math.cos(t))],
        // Two lobes that cross in the middle. Half the amount reads as a bow with one lobe pulled through.
        bow: (t, f) => {
            const w = Math.min(1, t / 0.8, (TAU - t) / 0.8);
            return [f.D * 1.25 * Math.sin(t), f.D * 0.95 * Math.sin(2 * t) * w * w * (3 - 2 * w)];
        },
        tangle: (t, f) => [f.D * 1.25 * Math.sin(3 * t) * swell(t), f.D * (-1.1 * Math.cos(3 * t) + 0.35 * Math.sin(t)) * swell(t)],
        // Two waves at their own rates, one along and one across: a different knot for every seed.
        sign: (t, f) => [f.D * f.wx * Math.sin(f.p * t + f.ph) * swell(t), f.D * Math.sin(f.q * t) * swell(t)],
        // A heart at scale D, drawn from its cleft: round one lobe to the point, up the other back to
        // the cleft, then straight down the middle to the point, where the line carries on. The point
        // lies 22 D along the line, so r is 22 D / TAU.
        heart: (t, f) => {
            const drop = 0.75 * TAU;
            if (t >= drop) return [22 * f.D * (t - drop) / (TAU - drop) - f.r * t, 0];
            const a = t / 0.75;
            const down = 5 - (13 * Math.cos(a) - 5 * Math.cos(2 * a) - 2 * Math.cos(3 * a) - Math.cos(4 * a));
            return [down * f.D - f.r * t, 16 * Math.sin(a) ** 3 * f.D];
        }
    };

    function spring(key, start) {
        let s = springs.get(key);
        if (!s) {
            s = { a: start, v: 0 };
            springs.set(key, s);
        }
        return s;
    }

    function rest(s, at) {
        s.a = at;
        s.v = 0;
    }

    // Advances one spring. True while it is in motion, including the frame it comes to rest.
    function step(s, target, stiffness, damping, dt, eps = 0.002) {
        const off = s.a - target;
        if (Math.abs(off) < eps && Math.abs(s.v) < eps * 12) {
            if (!off && !s.v) return false;
            rest(s, target);
            return true;
        }
        s.v += (-stiffness * off - damping * s.v) * dt;
        s.a += s.v * dt;
        return true;
    }

    // Every navigation is a full page load, so a thread that carries on from one page to the next
    // leaves its state here. Without storage it starts in place.
    function recall(key) {
        try {
            return JSON.parse(sessionStorage.getItem('thread:' + key));
        } catch {
            return null;
        }
    }

    function remember(key, value) {
        try {
            sessionStorage.setItem('thread:' + key, JSON.stringify(value));
        } catch {
            // Storage is off or full.
        }
    }

    function forget(key) {
        try {
            sessionStorage.removeItem('thread:' + key);
        } catch {
            // Storage is off.
        }
    }

    // Baselines. at(s) gives the point at distance s and the unit tangent there.
    function line(x0, y0, x1, y1) {
        const L = Math.hypot(x1 - x0, y1 - y0);
        const tx = (x1 - x0) / L;
        const ty = (y1 - y0) / L;
        return { L, at: s => [x0 + tx * s, y0 + ty * s, tx, ty] };
    }

    // Straight pieces laid end to end, with the pen lifted where one ends and the next begins: a thread
    // that runs through words wrapping onto several lines. lifts holds the distance at which each later
    // piece starts.
    function pieces(segments) {
        const parts = segments.map(([x0, y0, x1, y1]) => line(x0, y0, x1, y1));
        const starts = [];
        let L = 0;
        for (const part of parts) {
            starts.push(L);
            L += part.L;
        }
        return {
            L,
            lifts: starts.slice(1),
            at: s => {
                let i = parts.length - 1;
                while (i > 0 && s < starts[i]) i--;
                return parts[i].at(s - starts[i]);
            }
        };
    }

    function spline(ctrl) {
        const points = [];
        const end = ctrl.length - 1;
        for (let i = 0; i < end; i++) {
            const p0 = ctrl[Math.max(0, i - 1)], p1 = ctrl[i], p2 = ctrl[i + 1], p3 = ctrl[Math.min(end, i + 2)];
            for (let k = 0; k < 28; k++) {
                const t = k / 28, t2 = t * t, t3 = t2 * t;
                points.push([0, 1].map(c => 0.5 * (2 * p1[c] + (p2[c] - p0[c]) * t
                    + (2 * p0[c] - 5 * p1[c] + 4 * p2[c] - p3[c]) * t2
                    + (3 * p1[c] - p0[c] - 3 * p2[c] + p3[c]) * t3)));
            }
        }
        points.push(ctrl[end]);
        const run = [0];
        for (let i = 1; i < points.length; i++) {
            run.push(run[i - 1] + Math.hypot(points[i][0] - points[i - 1][0], points[i][1] - points[i - 1][1]));
        }
        const L = run[run.length - 1];
        const pos = s => {
            s = Math.max(0, Math.min(L, s));
            let lo = 0, hi = run.length - 1;
            while (hi - lo > 1) {
                const mid = (lo + hi) >> 1;
                if (run[mid] <= s) lo = mid; else hi = mid;
            }
            const u = (s - run[lo]) / (run[hi] - run[lo] || 1);
            return [points[lo][0] + (points[hi][0] - points[lo][0]) * u, points[lo][1] + (points[hi][1] - points[lo][1]) * u];
        };
        return {
            L,
            at: s => {
                const p = pos(s), a = pos(s - 5), b = pos(s + 5);
                const d = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1;
                return [p[0], p[1], (b[0] - a[0]) / d, (b[1] - a[1]) / d];
            }
        };
    }

    const unit = s => Math.min(1, Math.max(0, s.a));

    // Walks the baseline and pushes each point along and across it by the features and waves there.
    // The line runs from its tail to its head, so it can draw itself in and unwind again.
    function trace(th, now) {
        const out = [];
        const head = th.reveal ? unit(th.reveal) * th.base.L : th.base.L;
        const tail = th.tail ? unit(th.tail) * th.base.L : 0;
        // A thread drawn in depth also needs how far each point stands off the page: a loop leans out
        // on its way up and back in on its way down, so it crosses over itself.
        const zs = metal && th.banded ? [] : null;
        th.zs = zs;
        if (head - tail < 0.5) return out;
        for (let s = tail; ;) {
            let along = 0, across = 0, depth = 0;
            let stride = th.waves.length ? Math.min(th.step, 5) : th.step;
            for (const f of th.loops) {
                const at = f.pos ? f.pos.a : f.s0;
                const t = (s - at) / f.r;
                if (t < 0) {
                    stride = Math.min(stride, Math.max(0.6, at - s));
                    continue;
                }
                if (t > TAU) continue;
                const [push, rise] = SHAPES[f.shape](t, f);
                // A loop that is sliding along the thread leans back, and swings upright when it arrives.
                const lean = f.pos ? Math.max(-1.4, Math.min(1.4, f.pos.v / 650)) * rise * 0.55 : 0;
                along += f.amount.a * (push - lean);
                across += f.amount.a * rise * f.side;
                depth += f.amount.a * Math.sin(t) * f.D * 0.4;
                stride = Math.min(stride, f.r * f.res);
            }
            for (const w of th.waves) {
                const age = (now - w.t0) / 1000;
                const fade = Math.exp(-age / w.life);
                for (const dir of [-1, 1]) {
                    const u = (s - w.x - dir * w.speed * age) / w.width;
                    if (u > -3 && u < 3) across += w.amp * fade * Math.exp(-u * u) * Math.cos(2.2 * u);
                }
            }
            const b = th.base.at(s);
            out.push(b[0] + b[2] * along - b[3] * across, b[1] + b[3] * along + b[2] * across);
            if (zs) zs.push(depth);
            if (s >= head) break;
            let next = Math.min(head, s + stride);
            // Where the pen lifts, the line ends a hair before the next piece starts and a NaN pair marks the gap.
            const lift = th.base.lifts && th.base.lifts.find(at => at > s && at <= next);
            if (lift !== undefined) {
                if (s < lift - 0.01) {
                    next = lift - 0.01;
                } else {
                    out.push(NaN, NaN);
                    if (zs) zs.push(0);
                    next = lift;
                }
            }
            s = next;
        }
        return out;
    }

    // The line is painted in short runs, each with a paper-coloured casing under it. A later run
    // that crosses an earlier one leaves a small gap in it, which reads as over and under.
    function paint(th, now) {
        const p = trace(th, now);
        if (metal && th.banded) {
            metal.draw(th, p, th.zs);
            return;
        }
        const n = p.length / 2;
        const run = th.cased ? 7 : Math.max(1, n);
        let k = 0;
        const stroke = (d, cls = 'line') => {
            let path = th.svg.children[k++];
            if (!path) {
                path = document.createElementNS(NS, 'path');
                th.svg.appendChild(path);
            }
            if (path.getAttribute('class') !== cls) path.setAttribute('class', cls);
            path.setAttribute('d', d);
        };
        if (th.wire) {
            // Where the pen lifts, each piece is braided on its own.
            for (let from = 0, i = 0; i <= n; i++) {
                if (i < n && !Number.isNaN(p[2 * i])) continue;
                if (i - from > 1) braid(th.wire, p.slice(2 * from, 2 * i), stroke);
                from = i + 1;
            }
            while (th.svg.children.length > k) th.svg.lastChild.remove();
            return;
        }
        for (let i = 0; i < n - 1; i += run) {
            const j = Math.min(n - 1, i + run);
            let d = '';
            let pen = false;
            for (let m = i; m <= j; m++) {
                if (Number.isNaN(p[2 * m])) {
                    pen = false;
                    continue;
                }
                d += `${pen ? 'L' : 'M'}${p[2 * m].toFixed(1)} ${p[2 * m + 1].toFixed(1)}`;
                pen = true;
            }
            if (th.cased) stroke(d, 'case');
            stroke(d);
        }
        while (th.svg.children.length > k) th.svg.lastChild.remove();
    }

    // A wire is a few strands twisted round the drawn line. Each strand swings from one side of the
    // line to the other once per twist and bulges loose where it has a loose stretch. The strands are
    // painted in short runs, each with a paper-coloured casing under it, and in every run they go down
    // from the back of the twist to the front, so each crossing reads as over and under.
    function braid(wire, p, stroke) {
        const n = p.length / 2;
        const run = [0];
        for (let i = 1; i < n; i++) run.push(run[i - 1] + Math.hypot(p[2 * i] - p[2 * i - 2], p[2 * i + 1] - p[2 * i - 1]));
        const turn = (i, strand) => TAU * run[i] / wire.twist + strand.phase;
        const strands = wire.strands.map(strand => {
            const out = [];
            for (let i = 0; i < n; i++) {
                const a = Math.max(0, i - 1), b = Math.min(n - 1, i + 1);
                const dx = p[2 * b] - p[2 * a], dy = p[2 * b + 1] - p[2 * a + 1];
                const d = Math.hypot(dx, dy) || 1;
                let off = wire.width * Math.sin(turn(i, strand));
                for (const loose of strand.loose) {
                    const u = (run[i] - loose.at * run[n - 1]) / loose.span;
                    if (u > -3 && u < 3) off += loose.lift * Math.exp(-u * u);
                }
                out.push(p[2 * i] - dy / d * off, p[2 * i + 1] + dx / d * off);
            }
            return out;
        });
        for (let i = 0; i < n - 1; i += 3) {
            const j = Math.min(n - 1, i + 3), mid = (i + j) >> 1;
            const depth = k => Math.cos(turn(mid, wire.strands[k]));
            const order = wire.strands.map((_, k) => k).sort((a, b) => depth(a) - depth(b));
            for (const k of order) {
                let d = '';
                for (let m = i; m <= j; m++) d += `${m > i ? 'L' : 'M'}${strands[k][2 * m].toFixed(1)} ${strands[k][2 * m + 1].toFixed(1)}`;
                stroke(d, 'case');
                stroke(d, 'strand-' + k);
            }
        }
    }

    function clear(host) {
        const th = drawn.get(host);
        if (!th) return;
        th.svg.remove();
        threads = threads.filter(t => t !== th);
        drawn.delete(host);
    }

    // Draws one thread on a host, in place of the one it had. enter starts it undrawn. An inline
    // thread goes first inside its host, beside the words, in place of one laid over the host.
    function mount(host, o) {
        clear(host);
        // A copy of an earlier drawing outlives its thread when another script rewrites the host's markup.
        for (const copy of host.querySelectorAll(':scope > svg.thread')) copy.remove();
        const now = performance.now();
        const svg = document.createElementNS(NS, 'svg');
        svg.setAttribute('class', o.cls ? 'thread ' + o.cls : 'thread');
        svg.setAttribute('aria-hidden', 'true');
        if (o.inline) host.prepend(svg); else host.append(svg);
        const th = { svg, base: o.base, loops: o.loops, step: o.step || 4000, cased: o.cased !== false, plucky: o.plucky, wire: o.wire, banded: o.banded, waves: [] };
        if (o.reveal) {
            th.revealTo = o.reveal.to ?? 1;
            th.reveal = spring(o.reveal.key, th.revealTo);
            th.revealAt = now + (o.reveal.delay || 0);
            if (o.enter && !still) rest(th.reveal, 0);
            if (still) rest(th.reveal, th.revealTo);
        }
        for (const f of th.loops) {
            f.shape = f.shape || 'loop';
            f.res = f.res || 0.2;
            f.amount = spring(f.key, f.target);
            if (f.slide) f.pos = spring(f.key + '/at', f.s0);
            if (o.enter && !still) rest(f.amount, 0);
            if (still) {
                rest(f.amount, f.target);
                if (f.pos) rest(f.pos, f.s0);
            }
            f.side = f.side || 1;
            f.from = now + (f.delay || 0);
        }
        paint(th, now);
        threads.push(th);
        drawn.set(host, th);
        return th;
    }

    function tick(now) {
        const dt = Math.min(0.034, (now - last) / 1000);
        last = now;
        let busy = false;
        threads = threads.filter(th => th.svg.isConnected);
        for (const th of threads) {
            let moved = false;
            if (th.reveal) {
                if (now < th.revealAt) busy = busy || th.reveal.a !== th.revealTo;
                else if (step(th.reveal, th.revealTo, 46, 12, dt)) moved = true;
            }
            if (th.tail) {
                if (now < th.tailAt) busy = true;
                else if (step(th.tail, 1, 40, 12, dt)) moved = true;
            }
            for (const f of th.loops) {
                if (f.drift) {
                    f.ph += dt * f.drift;
                    moved = true;
                }
                if (now < f.from) {
                    busy = busy || f.amount.a !== f.target || (f.pos && f.pos.a !== f.s0);
                    continue;
                }
                if (step(f.amount, f.target, f.k || 90, f.c || 8.5, dt)) moved = true;
                if (f.pos && step(f.pos, f.s0, 62, 9, dt, 0.25)) moved = true;
            }
            if (th.waves.length) {
                th.waves = th.waves.filter(w => (now - w.t0) / 1000 < w.life * 3.3);
                moved = true;
            }
            if (moved) {
                paint(th, now);
                busy = true;
            }
        }
        frame = busy ? requestAnimationFrame(tick) : 0;
    }

    function kick() {
        if (frame || still) return;
        last = performance.now();
        frame = requestAnimationFrame(tick);
    }

    // A part with no size yet, in a closed collapse, tab, dialog or <details> or in a row a script hides,
    // waits here and is drawn in the first frame it has one. The observer reports after layout and before
    // paint, so the frame that first shows the part shows its thread, and nothing else on the page is redrawn.
    const waiting = new WeakSet();
    const unseen = new ResizeObserver(entries => {
        const shown = new Set();
        for (const entry of entries) {
            const el = entry.target;
            if (!el.clientWidth || !el.clientHeight) continue;
            unseen.unobserve(el);
            waiting.delete(el);
            shown.add(el);
        }
        if (!shown.size) return;
        blocks(false, shown);
        tabs(shown);
        progress(shown);
        todos(shown);
        knots(false, shown);
        kick();
    });

    function wait(el) {
        if (waiting.has(el)) return;
        waiting.add(el);
        unseen.observe(el);
    }

    // A row of words on one line. Hovering a word raises a bump under it. The loop under the
    // current word is one loop that slides along the line when the choice changes.
    function wordLine(host, id, words, o) {
        const R = host.getBoundingClientRect();
        const loops = [];
        let current = null;
        words.forEach((word, i) => {
            const w = word.getBoundingClientRect();
            const cx = w.left + w.width / 2;
            if (!w.width || (o.box && (cx < o.box.left + 8 || cx > o.box.right - 8))) return;
            // Centred under the word, and kept on the line under a short word at either end.
            const under = r => Math.max(0, Math.min(R.width - TAU * r, cx - R.left - Math.PI * r));
            loops.push({ key: `${id}/${i}`, r: 3, D: 8, s0: under(3), target: 0, word });
            if (word.classList.contains('active')) current = under(4.2);
        });
        const key = id + '/loop';
        if (!springs.has(key)) {
            const was = recall(id);
            const tied = Boolean(was && was.on && Number.isFinite(was.at));
            if (was) spring(key, tied ? 1 : 0);
            if (tied) spring(key + '/at', was.at);
        }
        remember(id, { on: current != null, at: current });
        // With no current word the loop unties where it stands.
        const stand = springs.get(key + '/at');
        loops.push({ key, r: 4.2, D: o.D, slide: true, s0: current ?? (stand ? stand.a : 0), target: current == null ? 0 : 1 });
        mount(host, { plucky: true, base: line(0, o.y(R), R.width, o.y(R)), loops });
    }

    function nav() {
        const bar = document.querySelector('.navbar');
        const strip = bar && bar.querySelector('.navbar-links');
        if (!strip) return;
        wordLine(bar, 'nav', strip.querySelectorAll('.nav-link'), { D: 13, box: strip.getBoundingClientRect(), y: R => R.height - 16 });
    }

    function tabs(only) {
        document.querySelectorAll('.nav-tabs, .nav-pills').forEach(strip => {
            if (only && !only.has(strip)) return;
            if (!strip.clientWidth) {
                clear(strip);
                wait(strip);
                return;
            }
            // A stacked menu has no line to share.
            if (getComputedStyle(strip).flexDirection === 'column') {
                clear(strip);
                return;
            }
            const words = [...strip.querySelectorAll('.nav-link')];
            // The same strip on the next page has the same targets, so its loop slides across the load.
            const id = 'tabs/' + words.map(w => w.getAttribute('href') || w.dataset.bsTarget || '').join(' ');
            wordLine(strip, id, words, { D: 11, y: R => R.height + 1 });
        });
    }

    // After a heading the pen keeps going: the line runs on and throws three loops.
    function headings(enter) {
        document.querySelectorAll('main h1').forEach((h, i) => {
            clear(h);
            const range = document.createRange();
            range.selectNodeContents(h);
            const rects = range.getClientRects();
            if (!rects.length) return;
            const R = h.getBoundingClientRect();
            const end = rects[rects.length - 1];
            const size = parseFloat(getComputedStyle(h).fontSize);
            const x = end.right - R.left + size * 0.16;
            const y = end.bottom - R.top - size * 0.27;
            // The line stops short of whatever shares the heading's row, such as page actions.
            // Probed on the line and at mid-height of the words, where a control beside them sits,
            // looking through the pinned top bar where it covers a heading scrolled up under it.
            const free = s => [-0.4, 0].every(dy => {
                const hit = document.elementsFromPoint(R.left + x + s, R.top + y + dy * size)
                    .find(el => !el.closest('body > header'));
                return hit && hit.contains(h);
            });
            let reach = 0;
            while (reach < size * 3.3 && free(reach + size * 0.3)) reach += size * 0.3;
            if (reach < size) return;
            const loops = [
                { r: 0.11, D: 0.34, side: -1, s0: 0.34, delay: 220 },
                { r: 0.075, D: 0.2, side: -1, s0: 1.2, delay: 330 },
                { r: 0.09, D: 0.26, side: 1, s0: 1.95, delay: 440 }
            ].filter(f => (f.s0 + f.r * TAU) * size <= reach)
                .map((f, n) => ({ ...f, key: `h1/${i}/${n}`, r: f.r * size, D: f.D * size, s0: f.s0 * size, target: 1 }));
            mount(h, { base: line(x, y, x + reach, y), enter, reveal: { key: 'h1/' + i, delay: 80 }, loops });
        });
    }

    // Every block starts with a rule that draws itself in and ties one small knot. Not a block
    // inside a block, which is a row of it, nor one that has an edge: a picture or a knot drawing
    // on top, or the outline the stylesheet gives a block that floats, alone or in a floating group.
    const EDGED = '.card .card, .position-absolute, .position-fixed, :is(.position-absolute, .position-fixed) > *, :has(> img:first-child, > a:first-child > img, > [data-thread="knot"]:first-child)';
    function blocks(enter, only) {
        let order = 0;
        document.querySelectorAll('.card, .stat').forEach((card, i) => {
            if (only && !only.has(card)) return;
            if (card.matches(EDGED)) {
                clear(card);
                return;
            }
            if (!card.clientWidth) {
                clear(card);
                wait(card);
                return;
            }
            const delay = enter ? Math.min(800, 60 + 45 * order++) : 0;
            mount(card, {
                plucky: true, enter, base: line(0, 0, card.clientWidth, 0),
                reveal: { key: 'card/' + i, delay },
                loops: [{ key: `card/${i}/knot`, r: 3, D: 8, s0: 10, target: 1, delay: delay + 260 }]
            });
        });
    }

    // Progress is counted in loops, one per tenth. A bar that holds a label or several fills stays a bar.
    // The stylesheet repeats this test to give a bar its threaded shape before the loops exist.
    function progress(only) {
        document.querySelectorAll('.progress').forEach((bar, i) => {
            if (only && !only.has(bar)) return;
            const fills = bar.querySelectorAll('.progress-bar');
            const source = bar.hasAttribute('aria-valuenow') ? bar : fills[0];
            const value = source ? parseFloat(source.getAttribute('aria-valuenow')) : NaN;
            if (fills.length !== 1 || fills[0].textContent.trim() || Number.isNaN(value)) {
                clear(bar);
                return;
            }
            if (!bar.clientWidth) {
                clear(bar);
                wait(bar);
                return;
            }
            const min = parseFloat(source.getAttribute('aria-valuemin')) || 0;
            const max = parseFloat(source.getAttribute('aria-valuemax')) || 100;
            const filled = Math.round(10 * (value - min) / (max - min));
            const gap = bar.clientWidth / 10;
            const loops = [];
            for (let j = 0; j < 10; j++) {
                loops.push({
                    key: `progress/${i}/${j}`, r: gap / TAU * 0.9, D: Math.min(8, Math.max(3.2, gap * 0.46)),
                    side: -1, s0: j * gap + gap * 0.05, target: j < filled ? 1 : 0
                });
            }
            mount(bar, { base: line(0, 15, bar.clientWidth, 15), cased: false, loops });
        });
    }

    // A control that commits the member to something carries a bow beside its words: a straight
    // thread while open, half tied while it waits for approval, tied once done. A toggle with no
    // state of its own follows aria-pressed, which its script flips in place.
    const TIED = { open: 0, pending: 0.5, done: 1 };
    const held = new Map();
    function tied(el) {
        const state = el.dataset.threadState || (el.getAttribute('aria-pressed') === 'true' ? 'done' : 'open');
        return TIED[state] ?? 0;
    }

    // Ties the bow on a control, from where the same bow was on the last page or before the control was
    // swapped. Returns where that was, so a caller can tell a commitment just made.
    function bow(el) {
        const key = 'bow/' + el.dataset.threadKey;
        const target = tied(el);
        if (!held.has(key)) {
            const was = recall(key);
            held.set(key, Number.isFinite(was) ? was : target);
            spring(key, still ? target : held.get(key));
        }
        const before = held.get(key);
        held.set(key, target);
        remember(key, target);
        mount(el, {
            inline: true, cls: 'bow', base: line(1, 9, 29, 9),
            loops: [{ key, shape: 'bow', r: 1, D: 6, s0: 15 - Math.PI, res: 0.08, k: 150, c: 7, target }]
        });
        return before;
    }

    // Bows that came out tied tighter than on the last page, by key.
    const risen = new Set();
    function bows() {
        document.querySelectorAll('[data-thread="bow"]').forEach(el => {
            if (tied(el) > bow(el)) risen.add(el.dataset.threadKey);
        });
    }

    // A commitment being undone: the bow unties where it is, and the same bow on the next page starts untied.
    function untie(el) {
        const th = drawn.get(el);
        if (!th) return;
        th.loops[0].target = 0;
        th.loops[0].from = 0;
        remember('bow/' + el.dataset.threadKey, 0);
        kick();
    }

    // A control that undoes its commitment in place is disabled by its script while the request runs. The
    // bow unties meanwhile, and ties again if the control comes back with the commitment still made. Only
    // the control that was pressed loosens: a script may disable its siblings for the same request too.
    let pressed = null;
    const loose = new WeakSet();
    function loosen(el) {
        if (el !== pressed && !loose.has(el)) return;
        bow(el);
        if (el.disabled) {
            loose.add(el);
            untie(el);
        } else {
            loose.delete(el);
        }
    }

    // An open task is a tangle where its mark would be, and a done one a straight thread that runs on
    // through its title. Tasks are done on other pages, so each task's state is kept between visits.
    // For one done since the last visit the tangle pulls straight, then the thread runs through the words.
    function todos(only) {
        document.querySelectorAll('[data-thread="todo"]').forEach(item => {
            if (only && !only.has(item)) return;
            const id = item.dataset.threadKey;
            const key = 'todo/' + id;
            const strike = 'strike/' + id;
            const done = item.dataset.threadState === 'done';
            let untangle = false;
            if (!springs.has(key)) {
                untangle = done && recall(key) === 'open' && !still;
                remember(key, done ? 'done' : 'open');
                if (untangle) {
                    spring(key, 1);
                    spring(strike, 0);
                    spring(strike + '/loop', 0);
                }
            }
            const mark = item.querySelector('[data-thread-part="mark"]');
            if (mark) {
                mount(mark, {
                    base: line(2, 17, 50, 17),
                    loops: [{ key, shape: 'tangle', r: 16 / TAU, D: 7, s0: 18, res: 0.05, target: done ? 0 : 1, delay: untangle ? 450 : 0 }]
                });
            }
            const title = item.querySelector('[data-thread-part="title"]');
            if (!title) return;
            if (!done) {
                clear(title);
                return;
            }
            const lines = [...title.getClientRects()].filter(r => r.width);
            if (!lines.length) {
                // An inline title reports no size of its own while hidden, so its task waits instead.
                wait(item);
                return;
            }
            // One piece through each line of a title that wraps, measured from the first line, which is
            // where an inline title places what it holds. The thread enters before the words and runs on after.
            const [first] = lines;
            const segments = lines.map((r, n) => {
                const y = r.top - first.top + r.height * 0.56;
                return [r.left - first.left - (n ? 2 : 6), y, r.right - first.left + (n === lines.length - 1 ? 26 : 2), y];
            });
            const base = segments.length > 1 ? pieces(segments) : line(...segments[0]);
            mount(title, {
                cased: false, base,
                reveal: { key: strike, delay: untangle ? 1000 : 0 },
                loops: [{ key: strike + '/loop', r: 2.8, D: 7.5, side: -1, s0: base.L - 30, target: 1, delay: untangle ? 1380 : 0 }]
            });
        });
    }

    // Every Kiez without a photo gets a knot drawing of its own, picked by its seed. The seed also
    // sets --knot-tint, a number from 0 to 1 that the stylesheet turns into the drawing's colour.
    function knots(enter, only) {
        let order = 0;
        document.querySelectorAll('[data-thread="knot"]').forEach((box, i) => {
            if (only && !only.has(box)) return;
            const w = box.clientWidth, h = box.clientHeight;
            if (!w || !h) {
                clear(box);
                wait(box);
                return;
            }
            const name = box.dataset.threadSeed || String(i);
            let hash = 0;
            for (const ch of name) hash = (hash * 31 + ch.charCodeAt(0)) % 997;
            const seed = 250 + hash % 115;
            box.style.setProperty('--knot-tint', ((seed - 250) / 114).toFixed(3));
            const span = w * 0.5, D = h * 0.33, p = 2 + seed % 3;
            let q = 3 + (seed >> 2) % 4;
            if (q === p) q++;
            mount(box, {
                enter, base: line(-10, h / 2, w + 10, h / 2),
                loops: [{
                    key: 'knot/' + name, shape: 'sign', r: span / TAU, D, wx: w * 0.3 / D, p, q, ph: seed % 7 * 0.9,
                    s0: (w + 20 - span) / 2, target: 1, res: 0.02, k: 60, c: 7, delay: enter ? Math.min(800, 60 + 45 * order++) : 0
                }]
            });
        });
    }

    // ——— Copper in depth ———
    // The margin wires are drawn in depth where the page is used with a mouse or trackpad: four copper
    // strands twisted round the drawn line as metal tubes that mirror a small room in the page's
    // colours, catch a glint from a light that follows the pointer and lie a little above their own
    // soft shadow. Every other thread, and the margin wires on a touch screen, stay copper lines, which
    // keeps a phone fast. The renderer's own canvas is the picture, a band of the page around the
    // window, so nothing is copied. The thread's springs drive it, so it ties, slides and waves as the
    // lines do, and nothing moves at rest. three.js loads once per page, when the margin wires are
    // first drawn. Where WebGL is missing or the library cannot load, the lines stay.
    const THREE_URL = 'https://cdn.jsdelivr.net/npm/three@0.170.0/build/three.module.min.js';
    const RING = 6, MOST = 4096;
    let metal = null;
    let metalAsked = false;
    const pointer = { x: NaN, y: NaN };

    function canMetal() {
        try {
            const probe = document.createElement('canvas');
            return typeof probe.getContext === 'function' && Boolean(probe.getContext('webgl2'));
        } catch {
            return false;
        }
    }

    function startMetal() {
        if (metalAsked) return;
        metalAsked = true;
        if (!matchMedia('(pointer: fine)').matches || !canMetal()) return;
        import(THREE_URL).then(T => {
            metal = foundry(T);
            const now = performance.now();
            for (const th of threads) if (th.banded) paint(th, now);
        }).catch(() => {
            // Offline or blocked: the lines stay.
        });
    }

    // The frame across a line of points in space at point k: the side within the page and the side
    // towards the viewer. The line never points at the viewer, so the frame never flips.
    function sideways(q, k, count) {
        const a = Math.max(0, k - 1), b = Math.min(count - 1, k + 1);
        let tx = q[3 * b] - q[3 * a], ty = q[3 * b + 1] - q[3 * a + 1];
        const tz = q[3 * b + 2] - q[3 * a + 2];
        const tl = Math.hypot(tx, ty, tz) || 1;
        tx /= tl;
        ty /= tl;
        const nl = Math.hypot(tx, ty) || 1;
        const nx = ty / nl, ny = -tx / nl;
        return [nx, ny, 0, ny * tz / tl, -nx * tz / tl, nx * ty - ny * tx];
    }

    function foundry(T) {
        const page = getComputedStyle(document.body);
        const tone = name => new T.Color(page.getPropertyValue(name).trim() || '#b8703a');
        const renderer = new T.WebGLRenderer({ antialias: true, alpha: true });
        renderer.setClearColor(0x000000, 0);
        renderer.toneMapping = T.NeutralToneMapping;
        const canvas = renderer.domElement;
        const size = { w: 0, h: 0, dpr: 0 };
        const scene = new T.Scene();

        // The room the copper mirrors: walls of the page's own colour, a warm skylight, and panels of
        // rosa and purple.
        const room = new T.Scene();
        room.add(new T.Mesh(new T.BoxGeometry(10, 10, 10), new T.MeshBasicMaterial({ color: tone('--h-bg'), side: T.BackSide })));
        for (const [name, glow, x, y, z, w, h] of [
            ['--h-warm-white', 6, 0, 4.9, 1, 7, 3],
            ['--h-thread', 4, -4.9, 0.5, 1.5, 3, 5],
            ['--h-gold', 4, 4.9, 1, -0.5, 3, 5],
            ['--h-copper-light', 16, 2, 2.5, 4.9, 1.4, 1.4]
        ]) {
            const panel = new T.Mesh(new T.PlaneGeometry(w, h), new T.MeshBasicMaterial({ color: tone(name).multiplyScalar(glow) }));
            panel.position.set(x, y, z);
            panel.lookAt(0, 0, 0);
            room.add(panel);
        }
        const pmrem = new T.PMREMGenerator(renderer);
        scene.environment = pmrem.fromScene(room, 0.03).texture;
        pmrem.dispose();

        const camera = new T.OrthographicCamera(0, 1, 0, -1, 1, 4000);
        camera.position.z = 2000;
        const sun = new T.DirectionalLight(0xfff4ea, 1.3);
        sun.position.set(-250, 400, 900);
        scene.add(sun);
        const spark = new T.PointLight(0xffffff, 7, 0, 0);
        scene.add(spark);

        const index = new Uint16Array((MOST - 1) * RING * 6);
        for (let i = 0, o = 0; i < MOST - 1; i++) {
            for (let j = 0; j < RING; j++) {
                const a = i * RING + j, b = i * RING + (j + 1) % RING;
                index.set([a, a + RING, b, b, a + RING, b + RING], o);
                o += 6;
            }
        }
        const shared = new T.BufferAttribute(index, 1);
        const metals = ['--h-copper', '--h-copper-dark', '--h-copper-light', '--h-copper'].map(name => new T.MeshStandardMaterial({
            color: tone(name), metalness: 1, roughness: 0.28
        }));
        // The shadow is the same tube again, flat and dark, a little down, right and behind: no shadow map.
        const shade = new T.MeshBasicMaterial({ color: 0x000000, transparent: true, opacity: 0.22, depthWrite: false });
        const pool = [];
        const strand = i => {
            while (pool.length <= i) {
                const geometry = new T.BufferGeometry();
                geometry.setIndex(shared);
                for (const attr of ['position', 'normal']) {
                    geometry.setAttribute(attr, new T.BufferAttribute(new Float32Array(MOST * RING * 3), 3).setUsage(T.DynamicDrawUsage));
                }
                const mesh = new T.Mesh(geometry, metals[pool.length % metals.length]);
                const shadow = new T.Mesh(geometry, shade);
                shadow.position.set(2.5, -3.5, -30);
                mesh.frustumCulled = false;
                shadow.frustumCulled = false;
                scene.add(mesh, shadow);
                pool.push({ mesh, shadow });
            }
            return pool[i];
        };

        // Rings of a tube along a line of points, written into a strand's buffers.
        function tube(q, count, radius, geometry) {
            const pos = geometry.attributes.position.array, nor = geometry.attributes.normal.array;
            for (let k = 0; k < count; k++) {
                const f = sideways(q, k, count);
                for (let j = 0; j < RING; j++) {
                    const a = TAU * j / RING, c = Math.cos(a), sn = Math.sin(a);
                    const nx = c * f[0] + sn * f[3], ny = c * f[1] + sn * f[4], nz = c * f[2] + sn * f[5];
                    const o = 3 * (k * RING + j);
                    nor[o] = nx;
                    nor[o + 1] = ny;
                    nor[o + 2] = nz;
                    pos[o] = q[3 * k] + radius * nx;
                    pos[o + 1] = q[3 * k + 1] + radius * ny;
                    pos[o + 2] = q[3 * k + 2] + radius * nz;
                }
            }
            geometry.attributes.position.needsUpdate = true;
            geometry.attributes.normal.needsUpdate = true;
            geometry.setDrawRange(0, Math.max(0, count - 1) * RING * 6);
        }

        // The wire takes its thickness from the stylesheet's width for its thread.
        function lookOf(th) {
            const width = parseFloat(getComputedStyle(th.svg).getPropertyValue('--thread-width')) || 1.6;
            const helix = width * 0.7;
            // About a dozen rings to each turn of the twist: enough for a smooth tube.
            return { helix, radius: width * 0.5, twist: helix * 26, gap: helix * 2.1 };
        }

        // The band of the page the picture covers: the window and four tenths of its height above and
        // below, drawn again when a scroll nears its edge.
        function draw(th, p, zs) {
            if (!th.picture) {
                while (th.svg.lastChild) th.svg.lastChild.remove();
                const holder = document.createElementNS(NS, 'foreignObject');
                holder.append(canvas);
                th.svg.append(holder);
                th.picture = { holder };
            }
            const look = th.look || (th.look = lookOf(th));
            const W = document.documentElement.clientWidth, H = innerHeight;
            const top = -th.svg.getBoundingClientRect().top;
            th.band = { top: Math.round(top - H * 0.4), bottom: Math.round(top - H * 0.4) + Math.round(H * 1.8) };
            const bh = th.band.bottom - th.band.top;
            const n = p.length / 2;
            let total = 0;
            for (let i = 1; i < n; i++) {
                if (!Number.isNaN(p[2 * i]) && !Number.isNaN(p[2 * i - 2])) total += Math.hypot(p[2 * i] - p[2 * i - 2], p[2 * i + 1] - p[2 * i - 1]);
            }
            // The line resampled by length, piece by piece where the pen lifts or the band ends, as
            // points in space.
            const gap = Math.max(look.gap, total / (MOST - 1));
            const reach = look.helix + look.radius + 20;
            const pieces = [];
            let piece = null, arc = 0, next = 0;
            const add = (x, y, z, at) => {
                if (y < th.band.top - reach || y > th.band.bottom + reach) {
                    piece = null;
                    return;
                }
                if (!piece) pieces.push(piece = { q: [], run: [] });
                if (piece.run.length >= MOST) return;
                piece.q.push(x, -y, z);
                piece.run.push(at);
            };
            for (let i = 0; i < n; i++) {
                if (Number.isNaN(p[2 * i])) {
                    piece = null;
                    continue;
                }
                if (i === 0 || Number.isNaN(p[2 * i - 2])) {
                    add(p[2 * i], p[2 * i + 1], zs[i], arc);
                    next = arc + gap;
                    continue;
                }
                const dx = p[2 * i] - p[2 * i - 2], dy = p[2 * i + 1] - p[2 * i - 1], dz = zs[i] - zs[i - 1];
                const len = Math.hypot(dx, dy) || 1e-6;
                for (; next <= arc + len; next += gap) {
                    const u = (next - arc) / len;
                    add(p[2 * i - 2] + dx * u, p[2 * i - 1] + dy * u, zs[i - 1] + dz * u, next);
                }
                arc += len;
            }

            const { holder } = th.picture;
            holder.setAttribute('x', 0);
            holder.setAttribute('y', th.band.top);
            holder.setAttribute('width', W);
            holder.setAttribute('height', bh);
            const dpr = Math.min(2, devicePixelRatio || 1);
            if (size.w !== W || size.h !== bh || size.dpr !== dpr) {
                Object.assign(size, { w: W, h: bh, dpr });
                renderer.setPixelRatio(dpr);
                renderer.setSize(W, bh);
            }

            let used = 0;
            for (const pc of pieces) {
                const count = pc.run.length;
                if (count < 2) continue;
                for (let k = 0; k < 4; k++) {
                    const loose = th.wire ? th.wire.strands[k % th.wire.strands.length].loose : [];
                    const q = new Float32Array(count * 3);
                    for (let m = 0; m < count; m++) {
                        const f = sideways(pc.q, m, count);
                        let r = look.helix;
                        for (const l of loose) {
                            const u = (pc.run[m] - l.at * total) / l.span;
                            if (u > -3 && u < 3) r += Math.abs(l.lift) * 0.6 * Math.exp(-u * u);
                        }
                        const turn = TAU * pc.run[m] / look.twist + k * TAU / 4, c = Math.cos(turn) * r, sn = Math.sin(turn) * r;
                        for (let d = 0; d < 3; d++) q[3 * m + d] = pc.q[3 * m + d] + c * f[d] + sn * f[d + 3];
                    }
                    const { mesh, shadow } = strand(used++);
                    mesh.visible = shadow.visible = true;
                    tube(q, count, look.radius, mesh.geometry);
                }
            }
            for (let i = used; i < pool.length; i++) pool[i].mesh.visible = pool[i].shadow.visible = false;

            Object.assign(camera, { left: 0, right: W, top: -th.band.top, bottom: -th.band.bottom });
            camera.updateProjectionMatrix();
            glint(th);
        }

        // The glint sits where the pointer is, or high on the right before the pointer has moved.
        function glint(th) {
            const top = -th.svg.getBoundingClientRect().top;
            if (Number.isFinite(pointer.x)) spark.position.set(pointer.x, -(pointer.y + top), 140);
            else spark.position.set(document.documentElement.clientWidth * 0.82, -(top + innerHeight * 0.18), 140);
            renderer.render(scene, camera);
        }

        // The glint follows the pointer. Only the light moves, so the wire is not rebuilt, only drawn
        // again, once a frame at most.
        if (!still) {
            let queued = false;
            addEventListener('pointermove', e => {
                pointer.x = e.clientX;
                pointer.y = e.clientY;
                if (queued) return;
                queued = true;
                requestAnimationFrame(() => {
                    queued = false;
                    for (const th of threads) if (th.picture && th.svg.isConnected) glint(th);
                });
            }, { passive: true });
        }

        return { draw };
    }

    // ——— The wires in the margins ———
    // Two copper wires run from the top of the page, out from under the pinned bar, one down each margin
    // beside the page's column, to the foot of the page. They sway a little and throw many loops, all inside their
    // margin, so they never pass behind the words. Each only ever runs downwards, so neither crosses
    // itself or the other except within a loop. A margin too narrow for a wire has none.
    let pageHeight = 0;

    // Bases laid end to end with the pen lifted between them, as pieces() does for straight lines.
    function chain(parts) {
        const starts = [];
        let L = 0;
        for (const part of parts) {
            starts.push(L);
            L += part.L;
        }
        return {
            L,
            lifts: starts.slice(1),
            at: s => {
                let i = parts.length - 1;
                while (i > 0 && s < starts[i]) i--;
                return parts[i].at(s - starts[i]);
            }
        };
    }

    function backdrop(enter) {
        // The page's width without its scrollbar, which would otherwise cover the right margin's edge.
        const W = document.documentElement.clientWidth, H = innerHeight;
        let host = document.querySelector('.thread-backdrop');
        const main = document.querySelector('main');
        const column = main && (main.closest('.container') || main);
        const margins = [];
        if (W >= 900 && column) {
            const R = column.getBoundingClientRect(), style = getComputedStyle(column);
            const left = R.left + (parseFloat(style.paddingLeft) || 0), right = R.right - (parseFloat(style.paddingRight) || 0);
            if (left >= 36) margins.push({ x: left / 2, half: left / 2 - 6 });
            if (W - right >= 36) margins.push({ x: (W + right) / 2, half: (W - right) / 2 - 6 });
        }
        if (!margins.length) {
            if (host) host.remove();
            pageHeight = 0;
            return;
        }
        if (!host) {
            host = document.createElement('div');
            host.className = 'thread-backdrop';
            host.setAttribute('aria-hidden', 'true');
            document.body.append(host);
        }
        // As tall as the page's own content. The wires' box hangs from the page, not from the body, so it
        // never holds the page open.
        const D = Math.max(H, document.body.offsetHeight);
        host.style.height = D + 'px';
        pageHeight = D;
        // Each wire starts above the top of the page, so it comes out from under the bar.
        const start = -40;
        // Every page throws its own loops on the same course. The loops tie in on the first page of a
        // visit. On the next ones they slide from where they were on the last page, and those the last
        // page did not have tie in.
        const was = recall('margins');
        const first = enter && !Array.isArray(was);
        let page = 7;
        for (const ch of location.pathname) page = (page * 31 + ch.charCodeAt(0)) % 9973;
        const loops = [];
        const kept = [];
        let offset = 0;
        const parts = margins.map((m, k) => {
            let seed = 17 + k * 7919;
            const random = () => (seed = (seed * 4871 + 1237) % 9973) / 9973;
            let pickSeed = (101 + k * 31 + page) % 9973;
            const pick = () => (pickSeed = (pickSeed * 4871 + 1237) % 9973) / 9973;
            const spots = [];
            const throwLoop = (f, key, delay) => {
                const before = enter && !first && Array.isArray(was) && Array.isArray(was[k]) ? was[k][spots.length] : undefined;
                if (Number.isFinite(before)) spring(key + '/at', offset + before);
                else if (enter && !first) spring(key, 0);
                spots.push(f.s0);
                loops.push({ ...f, key, slide: true, s0: offset + f.s0, target: 1, delay });
            };
            const lo = m.x - m.half, hi = m.x + m.half;
            // The right margin draws one heart, in the first window's height of the page, on a straight
            // stretch of its course so it stands upright.
            const scale = Math.min(3.5, (2 * m.half - 10) / 32);
            const heart = m.x > W / 2 && scale >= 1 ? { y: start + H * 0.4, tall: 22 * scale } : null;
            // The course wanders from side to side of its margin on the way down, never back up.
            let ctrl = [[m.x, start]];
            for (let y = start + 40, x = m.x; y < D + 200; y += 70 + random() * 90) {
                x = Math.max(lo + 6, Math.min(hi - 6, x + (random() - 0.5) * m.half * 1.8));
                ctrl.push([x, y]);
            }
            if (heart) {
                ctrl = ctrl.filter(([, y]) => y < heart.y - 90 || y > heart.y + heart.tall + 90);
                ctrl.push([m.x, heart.y - 50], [m.x, heart.y], [m.x, heart.y + heart.tall], [m.x, heart.y + heart.tall + 50]);
                ctrl.sort((a, b) => a[1] - b[1]);
            }
            const base = spline(ctrl);
            const placed = [];
            // A feature's outline as points: the shape at its size, laid along the course from s0. The
            // points where it leaves and rejoins the course sit on the course, so only the points
            // standing away from it are kept.
            const outline = f => {
                const out = [];
                for (let t = 0; t <= TAU; t += 0.25) {
                    const [push, rise] = SHAPES[f.shape](t, f);
                    if (Math.abs(rise) < 6) continue;
                    const [x, y, tx, ty] = base.at(f.s0 + f.r * t);
                    out.push([x + tx * push - ty * rise * f.side, y + ty * push + tx * rise * f.side]);
                }
                return out;
            };
            // It fits when it stays in the margin and keeps clear of the rest of the course and of
            // the loops already thrown.
            const fits = f => {
                const shape = outline(f);
                if (!shape.length) return true;
                if (shape.some(([x]) => x < lo + 2 || x > hi - 2)) return false;
                const top = Math.min(...shape.map(q => q[1])) - 8, foot = Math.max(...shape.map(q => q[1])) + 8;
                const near = ([x, y], q) => q.some(([qx, qy]) => Math.abs(qx - x) < 7 && Math.abs(qy - y) < 7);
                for (let s = Math.max(0, f.s0 - 400); s < Math.min(base.L, f.s0 + 400); s += 4) {
                    if (s > f.s0 - 6 && s < f.s0 + TAU * f.r + 6) continue;
                    const [x, y] = base.at(s);
                    if (y > top && y < foot && near([x, y], shape)) return false;
                }
                return !placed.slice(-3).some(q => q.some(pt => near(pt, shape)));
            };
            let keepOut = null;
            if (heart) {
                let at = 0;
                while (at < base.L && base.at(at)[1] < heart.y) at += 1;
                const f = { shape: 'heart', res: 0.03, r: heart.tall / TAU, D: scale, side: -1, s0: at };
                placed.push(outline(f));
                loops.push({ ...f, key: `margin/${k}/heart`, s0: offset + at, target: 1, delay: first ? 500 : 0 });
                if (enter && !first) spring(`margin/${k}/heart`, 1);
                keepOut = [at - 7 * scale - 20, at + heart.tall + 20];
            }
            const room = Math.min(70, m.half * 0.9);
            for (let at = 30 + pick() * 20; room >= 5 && at < base.L - 60;) {
                if (keepOut && at + 2 * room > keepOut[0] && at < keepOut[1]) {
                    at = keepOut[1];
                    keepOut = null;
                    continue;
                }
                const roll = pick();
                // Big loops, small ones and tangles, in a playful mix.
                const kind = roll < 0.4 ? 'big' : roll < 0.75 ? 'small' : 'tangle';
                const want = kind === 'big' ? room * (0.7 + pick() * 0.3) : kind === 'small' ? Math.min(room, 6 + pick() * 7) : Math.min(room, 7 + pick() * 6);
                const [bx] = base.at(at);
                const lean = hi - bx > bx - lo ? -1 : 1;
                let done = null;
                for (let size = want; !done && size >= 5; size *= 0.75) {
                    for (const toward of [lean, -lean]) {
                        const [, , , ty] = base.at(at);
                        const f = kind === 'tangle'
                            ? { shape: 'tangle', res: 0.05, r: size * 0.9, D: size * 0.6, s0: at }
                            : { shape: 'loop', res: 0.2, r: size / 2.1, D: size, s0: at };
                        // Across the course is to its left at side 1: a course heading down has its left on the page's right.
                        f.side = toward * (ty > 0 ? -1 : 1);
                        if (fits(f)) {
                            done = f;
                            break;
                        }
                    }
                }
                if (!done) {
                    at += 14;
                    continue;
                }
                placed.push(outline(done));
                throwLoop(done, `margin/${k}/${spots.length}`, enter ? Math.min(1600, 80 + at / 3) : 0);
                at += TAU * done.r + done.D + 8 + pick() * 40;
            }
            kept.push(spots);
            offset += base.L;
            return base;
        });
        remember('margins', kept);
        // The loose stretches sit at the same places on every page, as fractions of the drawn length.
        const wire = {
            twist: 64, width: 2.4,
            strands: [
                { phase: 0, loose: [{ at: 0.18, span: 34, lift: 5 }, { at: 0.71, span: 46, lift: -6 }] },
                { phase: TAU / 3, loose: [{ at: 0.43, span: 40, lift: -5 }] },
                { phase: 2 * TAU / 3, loose: [{ at: 0.29, span: 28, lift: -4 }, { at: 0.88, span: 38, lift: 5 }] }
            ]
        };
        // A redraw while the page opens, such as after a late web font, keeps the wave that is running.
        const running = drawn.get(host);
        const th = mount(host, { base: chain(parts), step: 6, enter: first, loops, wire, banded: true });
        if (running) th.waves = running.waves;
        startMetal();
        // On the next pages of a visit a wave runs down each wire as the page opens.
        if (enter && !first && !still) {
            let from = 0;
            for (const part of parts) {
                th.waves.push({ x: from, t0: performance.now(), amp: 9, speed: 950, width: 80, life: 0.8 });
                from += part.L;
            }
        }
    }

    // A good moment: the thread runs once and a bit around the control that was used, hugging its
    // outline, ties one small loop where it closes and then unwinds the way it came. It hangs from
    // the body, so no scrolling box around the control clips it.
    let rings = 0;
    function ring(el) {
        const R = el.getBoundingClientRect();
        if (still || !R.width) return;
        const cx = R.left + scrollX + R.width / 2, cy = R.top + scrollY + R.height / 2;
        const flat = Math.max(0, (R.width - R.height) / 2), half = Math.min(R.width, R.height) / 2;
        const ctrl = [];
        for (let i = 0; i <= 78; i++) {
            // A stadium walked clockwise from the bottom edge, drifting outwards so the second pass clears the first.
            const rr = half + 5 + i * 0.08, around = 4 * flat + TAU * rr;
            let d = ((0.62 + i / 64) % 1) * around;
            if (d < 2 * flat) {
                ctrl.push([cx - flat + d, cy - rr]);
                continue;
            }
            d -= 2 * flat;
            if (d < Math.PI * rr) {
                const t = d / rr - Math.PI / 2;
                ctrl.push([cx + flat + rr * Math.cos(t), cy + rr * Math.sin(t)]);
                continue;
            }
            d -= Math.PI * rr;
            if (d < 2 * flat) {
                ctrl.push([cx + flat - d, cy + rr]);
                continue;
            }
            const t = (d - 2 * flat) / rr + Math.PI / 2;
            ctrl.push([cx - flat + rr * Math.cos(t), cy + rr * Math.sin(t)]);
        }
        const key = 'ring/' + rings++;
        const base = spline(ctrl);
        const th = mount(document.body, {
            cls: 'ring', base, step: 4, cased: false, enter: true, reveal: { key },
            loops: [{ key: key + '/loop', r: 2.8, D: 7.5, side: -1, s0: base.L * 0.93, target: 1, delay: 380, c: 6 }]
        });
        th.tail = { a: 0, v: 0 };
        th.tailAt = performance.now() + 1050;
        kick();
        setTimeout(() => {
            if (drawn.get(document.body) === th) clear(document.body);
            springs.delete(key);
            springs.delete(key + '/loop');
        }, 2400);
    }

    function sync(enter) {
        nav();
        headings(enter);
        blocks(enter);
        tabs();
        progress();
        bows();
        todos();
        knots(enter);
        backdrop(enter);
        kick();
    }

    // On a phone the pinned bar has two rows and would cover a sixth of the screen. Scrolling down tucks
    // the logo row away and keeps the row of words with its thread, scrolling up brings it back. Near the
    // top of the page, while a menu of the bar is open, or while the keyboard focus is in it, the bar stays
    // whole. A tap leaves the focus on what was tapped, so only keyboard focus counts. The stylesheet moves
    // the bar by --nav-tuck, the height of the row above the words.
    function tuckOnScroll(words) {
        const header = words && words.closest('header');
        if (!header) return;
        const phone = matchMedia('(max-width: 899.98px)');
        const NUDGE = 8;
        let lastY = scrollY;
        let queued = false;
        const tucked = () => header.hasAttribute('data-nav-tucked');
        const busy = () => Boolean(header.querySelector(':focus-visible, .show, [aria-expanded="true"]'));
        const set = on => {
            if (on === tucked()) return;
            if (on) header.style.setProperty('--nav-tuck', `${words.getBoundingClientRect().top - header.getBoundingClientRect().top}px`);
            header.toggleAttribute('data-nav-tucked', on);
        };
        const update = () => {
            queued = false;
            const y = scrollY;
            if (!phone.matches || y < header.offsetHeight) {
                set(false);
                lastY = y;
                return;
            }
            // Small movements add up until they make a clear direction, so a jittery thumb does not flicker the bar.
            if (Math.abs(y - lastY) < NUDGE) return;
            set(y > lastY && !busy());
            lastY = y;
        };
        addEventListener('scroll', () => {
            if (queued) return;
            queued = true;
            requestAnimationFrame(update);
        }, { passive: true });
        header.addEventListener('focusin', e => {
            if (e.target instanceof Element && e.target.matches(':focus-visible')) set(false);
        });
        phone.addEventListener('change', update);
    }

    // The logo spins counterclockwise while the pointer rests on it. Let go, it swings back like a disc
    // with a weight at the bottom: gravity pulls it upright and it rocks until it settles. Only the image
    // turns: the ink disc behind it is round, so it looks the same at every angle.
    function spinLogo() {
        const brand = document.querySelector('.navbar-brand');
        const mark = brand && brand.querySelector('img');
        if (!mark || still) return;
        const SPIN = -4.2;
        const GRAVITY = 55;
        const DRAG = 2;
        let angle = 0;
        let speed = 0;
        let over = false;
        let last = 0;
        let running = 0;
        const turn = now => {
            const dt = Math.min(0.032, (now - last) / 1000 || 0.016);
            last = now;
            speed += over ? (SPIN - speed) * Math.min(1, dt * 5) : (-GRAVITY * Math.sin(angle) - DRAG * speed) * dt;
            angle += speed * dt;
            // At rest only when it hangs upright, not when it pauses at the top of a swing.
            if (!over && Math.abs(speed) < 0.02 && Math.abs(Math.sin(angle)) < 0.004 && Math.cos(angle) > 0) {
                angle = 0;
                speed = 0;
                running = 0;
                mark.style.transform = '';
                return;
            }
            mark.style.transform = `rotate(${angle}rad)`;
            running = requestAnimationFrame(turn);
        };
        const start = () => {
            if (running) return;
            last = performance.now();
            running = requestAnimationFrame(turn);
        };
        brand.addEventListener('mouseenter', () => {
            over = true;
            start();
        });
        brand.addEventListener('mouseleave', () => {
            over = false;
            start();
        });
    }

    let pending = 0;
    function redraw(delay) {
        clearTimeout(pending);
        pending = setTimeout(() => sync(false), delay);
    }

    // A commitment made through a form leaves the page, so the control it used is remembered on submit
    // (below). The page it lands on rings that control if it shows the success message of the action
    // and the control's bow came out tied tighter. Anything less, such as an error, rings nothing.
    const promised = recall('ring');
    forget('ring');

    sync(true);
    // The wire scrolls with the page. Only its picture is drawn again, when the window nears the edge
    // of the band it was drawn for.
    addEventListener('scroll', () => {
        const host = document.querySelector('.thread-backdrop');
        const th = host && drawn.get(host);
        if (th && th.band && (scrollY < th.band.top + innerHeight * 0.15 || scrollY + innerHeight > th.band.bottom - innerHeight * 0.15)) paint(th, performance.now());
    }, { passive: true });
    // A page that grows or shrinks gets wires of its new length.
    let growing = 0;
    new ResizeObserver(() => {
        clearTimeout(growing);
        growing = setTimeout(() => {
            if (pageHeight && Math.abs(Math.max(innerHeight, document.body.offsetHeight) - pageHeight) > 40) {
                backdrop(false);
                kick();
            }
        }, 150);
    }).observe(document.body);
    // Tells the stylesheet that drawing works here, so it can shape a part for its thread before the thread
    // is drawn, such as a progress bar that is revealed later.
    document.documentElement.setAttribute('data-thread-drawn', '');
    addEventListener('resize', () => redraw(120));
    // A late web font moves the end of a heading and the middle of a word.
    if (document.fonts) document.fonts.addEventListener('loadingdone', () => redraw(120));
    // Bootstrap moves the active class right after show.bs.tab, and the loop slides to it.
    document.addEventListener('show.bs.tab', () => redraw(0));
    // A page restored from the back-forward cache shows its controls as they were before it was left.
    addEventListener('pageshow', e => {
        if (!e.persisted) return;
        bows();
        kick();
    });
    const strip = document.querySelector('.navbar-links');
    if (strip) {
        strip.addEventListener('scroll', () => {
            nav();
            kick();
        });
    }
    tuckOnScroll(strip);
    spinLogo();

    // Captured, so it is known before the control's own script acts on the click.
    document.addEventListener('click', e => {
        pressed = e.target instanceof Element ? e.target.closest('[data-thread="bow"]') : null;
    }, true);

    // Parts that arrive after the page has loaded get their threads here: a table row a toggle swaps
    // in place, or a toggle that flips aria-pressed. A bow that ties tighter in place is a good moment.
    // A control whose script disables or enables it while a request runs loosens its bow.
    new MutationObserver(records => {
        const arrived = new Set();
        const busy = new Set();
        let counts = false;
        for (const r of records) {
            if (r.target instanceof SVGElement) continue;
            if (r.type === 'attributes') {
                if (!r.target.matches('[data-thread="bow"]')) continue;
                if (r.attributeName === 'disabled') busy.add(r.target);
                // Razor writes an empty data-thread-state for a null one: that is no state too.
                else if (!r.target.dataset.threadState) arrived.add(r.target);
                continue;
            }
            for (const n of r.addedNodes) {
                if (!(n instanceof Element)) continue;
                if (n.matches('[data-thread="bow"]')) arrived.add(n);
                n.querySelectorAll('[data-thread="bow"]').forEach(el => arrived.add(el));
                counts = counts || Boolean(n.querySelector('.progress'));
            }
        }
        if (counts) progress();
        for (const el of arrived) {
            if (!el.isConnected) continue;
            if (tied(el) > bow(el)) requestAnimationFrame(() => ring(el));
        }
        if (!still) {
            for (const el of busy) {
                if (el.isConnected) loosen(el);
            }
        }
        if (counts || arrived.size || busy.size) kick();
    }).observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ['aria-pressed', 'disabled'] });

    if (still) return;

    if (promised && Date.now() - promised.at < 30000 && risen.has(promised.key)
        && document.querySelector('[data-flash="success"]') && !document.querySelector('[data-flash="danger"]')) {
        const used = [...document.querySelectorAll('[data-thread="bow"]')].find(el => el.dataset.threadKey === promised.key);
        // Waits for the web fonts, which move the control, and lets the bow start tying first.
        (document.fonts ? document.fonts.ready : Promise.resolve()).then(() => setTimeout(() => ring(used), 200));
    }

    // On the window, so it hears a submit after the page's own handlers on the document: a confirm dialog that
    // is cancelled there has prevented it, and the bow stays as it is. The submission itself is never held back.
    // Taking a commitment on remembers the control for the ring. Withdrawing or leaving lands on a page
    // without the control, so the bow unties here while the browser fetches that page.
    addEventListener('submit', e => {
        const el = e.submitter;
        if (e.defaultPrevented || !el || !el.matches('[data-thread="bow"]')) return;
        if (tied(el) > 0) untie(el);
        else remember('ring', { key: el.dataset.threadKey, at: Date.now() });
    });

    // Under the pointer a word raises a bump, a block that is a link pulls its knot wide, and a Kiez's
    // knot drawing slowly knots itself anew for as long as the pointer stays on its block.
    function point(e, over) {
        const el = e.target instanceof Element && e.target.closest('.nav-link, a.card, .card:has(> [data-thread="knot"])');
        if (!el || el.contains(e.relatedTarget)) return;
        const knot = el.querySelector(':scope > [data-thread="knot"]');
        const block = !knot && el.matches('a.card');
        const th = drawn.get(knot || (block ? el : el.closest('.navbar, .nav-tabs, .nav-pills')));
        const loop = th && (knot || block ? th.loops[0] : th.loops.find(f => f.word === el));
        if (!loop) return;
        if (knot) {
            loop.drift = over ? 0.9 : 0;
            loop.target = over ? 1.12 : 1;
        } else {
            loop.target = block ? (over ? 2.1 : 1) : (over ? 0.5 : 0);
        }
        loop.from = 0;
        kick();
    }
    document.addEventListener('mouseover', e => point(e, true));
    document.addEventListener('mouseout', e => point(e, false));

    // A click on a control is felt by the block it lands in: a wave runs out along that block's thread.
    document.addEventListener('click', e => {
        if (!(e.target instanceof Element) || !e.target.closest('a[href], button, summary, [role="button"]')) return;
        for (let el = e.target; el && el !== document.body; el = el.parentElement) {
            const th = drawn.get(el);
            if (th && th.plucky) {
                th.waves.push({ x: e.clientX - el.getBoundingClientRect().left, t0: performance.now(), amp: 6, speed: 640, width: 22, life: 0.4 });
                kick();
                break;
            }
        }
    });
})();
