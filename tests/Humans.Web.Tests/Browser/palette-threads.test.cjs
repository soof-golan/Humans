const assert = require('node:assert/strict');
const { test } = require('node:test');
const { readFileSync } = require('node:fs');
const { resolve } = require('node:path');
const vm = require('node:vm');

const source = readFileSync(resolve(__dirname, '../../../src/Humans.Web/wwwroot/js/palettes/kiezburn.js'), 'utf8');

// Enough of an element for the thread engine: attributes, a tree, a box and the simple selectors it asks for.
class FakeElement {
    constructor(tag, attrs = {}, box = {}) {
        this.tagName = tag.toUpperCase();
        this.attrs = new Map(Object.entries(attrs));
        this.children = [];
        this.parentElement = null;
        this.box = { width: 0, height: 0, rects: null, ...box };
        this.disabled = false;
        this.style = { setProperty() {} };
        this.dataset = new Proxy({}, {
            get: (_, name) => this.attrs.get('data-' + String(name).replace(/[A-Z]/g, c => '-' + c.toLowerCase())),
        });
        this.classList = { contains: name => (this.attrs.get('class') ?? '').split(' ').includes(name) };
    }

    get className() { return this.attrs.get('class') ?? ''; }
    set className(value) { this.attrs.set('class', String(value)); }
    get clientWidth() { return this.box.width; }
    get clientHeight() { return this.box.height; }
    get offsetHeight() { return this.box.height; }
    get isConnected() { return this.root === true || (this.parentElement?.isConnected ?? false); }
    get lastChild() { return this.children[this.children.length - 1] ?? null; }
    get textContent() { return this.children.map(child => child.textContent).join(''); }
    getAttribute(name) { return this.attrs.has(name) ? this.attrs.get(name) : null; }
    setAttribute(name, value) { this.attrs.set(name, String(value)); }
    hasAttribute(name) { return this.attrs.has(name); }
    toggleAttribute(name, on) { if (on) this.attrs.set(name, ''); else this.attrs.delete(name); return on; }
    addEventListener(type, handler) { (this.listeners ??= []).push({ type, handler }); }
    fire(type) { (this.listeners ?? []).filter(l => l.type === type).forEach(l => l.handler({ target: this })); }

    append(child) {
        child.remove();
        child.parentElement = this;
        this.children.push(child);
        return child;
    }

    appendChild(child) { return this.append(child); }

    prepend(child) {
        child.remove();
        child.parentElement = this;
        this.children.unshift(child);
    }

    remove() {
        if (!this.parentElement) return;
        const siblings = this.parentElement.children;
        siblings.splice(siblings.indexOf(this), 1);
        this.parentElement = null;
    }

    getBoundingClientRect() {
        const { width, height, left = 0, top = 0 } = this.box;
        return { left, top, right: left + width, bottom: top + height, width, height };
    }

    getClientRects() { return this.box.rects ?? (this.box.width ? [this.getBoundingClientRect()] : []); }

    contains(node) {
        for (let at = node; at; at = at.parentElement) if (at === this) return true;
        return false;
    }

    closest(selector) {
        for (let at = this; at; at = at.parentElement) if (at.matches(selector)) return at;
        return null;
    }

    matches(selector) { return selector.split(',').some(part => matchesOne(this, part.trim())); }

    querySelectorAll(selector) {
        if (selector.startsWith(':scope > ')) return this.children.filter(c => c.matches(selector.slice(9)));
        const found = [];
        const walk = node => node.children.forEach(child => {
            if (child.matches(selector)) found.push(child);
            walk(child);
        });
        walk(this);
        return found;
    }

    querySelector(selector) { return this.querySelectorAll(selector)[0] ?? null; }
}

// A thread's svg sits at its host's top left corner.
class FakeSvgElement extends FakeElement {
    getBoundingClientRect() {
        const at = this.parentElement?.getBoundingClientRect() ?? { left: 0, top: 0 };
        return { left: at.left, top: at.top, right: at.left + 1, bottom: at.top + 1, width: 1, height: 1 };
    }
}

// Tag, classes and attribute tests in one compound selector. Anything with a combinator matches nothing.
function matchesOne(el, selector) {
    const parts = selector.match(/^([a-z0-9]*)((?:\.[\w-]+)*)((?:\[[^\]]+\])*)$/i);
    if (!parts) return false;
    const [, tag, classes, attributes] = parts;
    if (tag && el.tagName !== tag.toUpperCase()) return false;
    if (classes.split('.').filter(Boolean).some(name => !el.classList.contains(name))) return false;
    return (attributes.match(/\[[^\]]+\]/g) ?? []).every(test => {
        const [, name, value] = test.match(/^\[([\w-]+)(?:="([^"]*)")?\]$/);
        return value === undefined ? el.hasAttribute(name) : el.getAttribute(name) === value;
    });
}

// Runs the engine on a page made of the given elements, with frames, observers and listeners in hand.
function page(...elements) {
    return pageOn({}, ...elements);
}

// The same, on a screen described by env: phone makes the bar's two-row media query match.
function pageOn(env, ...elements) {
    const body = new FakeElement('body');
    body.root = true;
    elements.forEach(el => body.append(el));
    const storage = new Map();
    const frames = [];
    const windowListeners = [];
    const documentListeners = [];
    const observers = {};
    const created = [];
    let clock = 0;
    const sandbox = {
        document: {
            body,
            documentElement: new FakeElement('html', {}, { width: (env.width ?? 800) - (env.scrollbar ?? 0) }),
            querySelectorAll: selector => body.querySelectorAll(selector),
            querySelector: selector => body.querySelector(selector),
            createElementNS: (_, tag) => new FakeSvgElement(tag),
            createElement: tag => {
                created.push(tag);
                return new FakeElement(tag);
            },
            createTreeWalker: () => ({ nextNode: () => null }),
            createRange: () => ({ selectNodeContents() {}, getClientRects: () => [] }),
            elementsFromPoint: () => [],
            addEventListener: (type, handler, capture) => documentListeners.push({ type, handler, capture: Boolean(capture) }),
        },
        getComputedStyle: () => ({ getPropertyValue: name => (name === '--thread-draw' ? '1' : ''), flexDirection: 'row' }),
        matchMedia: query => ({
            matches: query.includes('pointer: fine') ? Boolean(env.fine) : Boolean(env.phone) && query.includes('max-width'),
            addEventListener() {},
        }),
        requestAnimationFrame: callback => frames.push(callback),
        performance: { now: () => clock },
        setTimeout: () => 0,
        clearTimeout: () => {},
        sessionStorage: {
            getItem: key => (storage.has(key) ? storage.get(key) : null),
            setItem: (key, value) => storage.set(key, String(value)),
            removeItem: key => storage.delete(key),
        },
        innerWidth: env.width ?? 800,
        innerHeight: env.height ?? 600,
        scrollX: 0,
        scrollY: 0,
        location: { pathname: '/' },
        addEventListener: (type, handler) => windowListeners.push({ type, handler }),
        MutationObserver: class {
            constructor(callback) { observers.mutation = callback; }
            observe() {}
        },
        // The first observer is the one that waits on parts with no size; later ones watch the page.
        ResizeObserver: class {
            constructor(callback) {
                this.first = !observers.resize;
                if (this.first) {
                    observers.resize = callback;
                    observers.watched = new Set();
                }
            }

            observe(el) { if (this.first) observers.watched.add(el); }
            unobserve(el) { if (this.first) observers.watched.delete(el); }
        },
        NodeFilter: { SHOW_TEXT: 4 },
        Element: FakeElement,
        SVGElement: FakeSvgElement,
    };
    vm.runInNewContext(source, sandbox);
    return {
        body,
        created,
        storage,
        observers,
        frames,
        submit: (submitter, defaultPrevented = false) => windowListeners
            .filter(l => l.type === 'submit')
            .forEach(l => l.handler({ submitter, defaultPrevented })),
        press: target => documentListeners
            .filter(l => l.type === 'click' && l.capture)
            .forEach(l => l.handler({ target })),
        // Runs at most n frames, for motion that goes on while the pointer stays.
        run: n => {
            for (let i = 0; i < n; i++) {
                const next = frames.shift();
                if (!next) return;
                clock += 16;
                next(clock);
            }
        },
        // Moves the window to y and lets the scroll's frame run.
        scrollTo: y => {
            sandbox.scrollY = y;
            windowListeners.filter(l => l.type === 'scroll').forEach(l => l.handler({}));
            const next = frames.shift();
            if (next) next(clock += 16);
        },
        // Runs frames until the engine asks for no more, and says whether it stopped by itself.
        settle: () => {
            for (let n = 0; n < 600; n++) {
                const next = frames.shift();
                if (!next) return true;
                clock += 16;
                next(clock);
            }
            return false;
        },
    };
}

const bow = (key, state) => new FakeElement('button', { 'data-thread': 'bow', 'data-thread-key': key, 'data-thread-state': state });
const drawnBow = el => el.children.find(child => child.matches('svg.thread'));
const line = el => drawnBow(el).children.filter(path => !path.matches('.case')).map(path => path.getAttribute('d')).join('');
const backdrop = ui => ui.body.children.find(child => child.className === 'thread-backdrop');
const heights = d => (d.match(/-?\d+(\.\d+)?/g) ?? []).map(Number).filter((_, i) => i % 2 === 1);

test('a submitted withdrawal unties its bow in place and the next page starts it untied', () => {
    const withdraw = bow('team:1', 'pending');
    const ui = page(withdraw);
    ui.settle();
    assert.equal(ui.storage.get('thread:bow/team:1'), '0.5');
    assert.ok(new Set(heights(line(withdraw))).size > 1);

    ui.submit(withdraw);

    assert.equal(ui.storage.get('thread:bow/team:1'), '0');
    assert.ok(ui.settle(), 'the untie comes to rest');
    assert.deepEqual([...new Set(heights(line(withdraw)))], [9]);
});

test('a submit that a confirm dialog cancelled leaves the bow tied', () => {
    const leave = bow('kiez:1', 'done');
    const ui = page(leave);
    ui.settle();
    const tied = line(leave);

    ui.submit(leave, true);

    assert.equal(ui.storage.get('thread:bow/kiez:1'), '1');
    assert.equal(ui.frames.length, 0);
    assert.equal(line(leave), tied);
});

test('taking a commitment on through a form remembers the control for the ring', () => {
    const join = bow('team:2', 'open');
    const ui = page(join);

    ui.submit(join);

    assert.equal(JSON.parse(ui.storage.get('thread:ring')).key, 'team:2');
    assert.equal(ui.storage.get('thread:bow/team:2'), '0');
});

test('only the pressed control loosens while its script runs the request with controls disabled', () => {
    const pressed = bow('fav:a:0', 'done');
    const sibling = bow('fav:a:2', 'done');
    const ui = page(pressed, sibling);
    const disabled = el => ({ type: 'attributes', attributeName: 'disabled', target: el });

    ui.press(pressed);
    pressed.disabled = sibling.disabled = true;
    ui.observers.mutation([disabled(pressed), disabled(sibling)]);

    assert.equal(ui.storage.get('thread:bow/fav:a:0'), '0');
    assert.equal(ui.storage.get('thread:bow/fav:a:2'), '1');

    pressed.disabled = sibling.disabled = false;
    ui.observers.mutation([disabled(pressed), disabled(sibling)]);

    assert.equal(ui.storage.get('thread:bow/fav:a:0'), '1');
    assert.ok(ui.settle(), 'the bow ties again and comes to rest');
});

// A page whose column leaves a margin of 120 pixels on each side of a 1440 pixel window.
const column = (left = 120, width = 1200) => {
    const box = new FakeElement('div', { class: 'container main-content' }, { width, height: 800, left });
    box.append(new FakeElement('main', {}, { width, height: 800, left }));
    return box;
};
const backdropPoints = ui => backdrop(ui).children[0].children
    .flatMap(path => (path.getAttribute('d').match(/-?\d+(\.\d+)?/g) ?? []).map(Number))
    .reduce((pairs, v, i, all) => (i % 2 ? pairs : [...pairs, [v, all[i + 1]]]), []);

test('without WebGL the margin wires tie their loops in as cased strands twisting over and under', () => {
    const ui = pageOn({ width: 1440, height: 900 }, column());
    assert.ok(ui.settle());
    const paths = backdrop(ui).children[0].children.map(path => path.getAttribute('class'));
    const strands = paths.filter(cls => cls !== 'case');
    assert.deepEqual([...new Set(strands)].sort(), ['strand-0', 'strand-1', 'strand-2']);
    assert.equal(paths.filter(cls => cls === 'case').length, strands.length);
    const fronts = [];
    for (let i = 2; i < strands.length; i += 3) fronts.push(strands[i]);
    assert.equal(new Set(fronts).size, 3);
});

test('a wire runs down each margin and never into the column', () => {
    const ui = pageOn({ width: 1440, height: 900 }, column());
    assert.ok(ui.settle());
    const points = backdropPoints(ui);
    assert.ok(points.some(([x]) => x < 120));
    assert.ok(points.some(([x]) => x > 1320));
    assert.deepEqual(points.filter(([x]) => x > 120 && x < 1320), []);
});

test('the right margin wire stays clear of a scrollbar', () => {
    const ui = pageOn({ width: 1440, height: 900, scrollbar: 16 }, column(120, 1184));
    assert.ok(ui.settle());
    const points = backdropPoints(ui);
    assert.ok(points.some(([x]) => x > 1304));
    assert.deepEqual(points.filter(([x]) => x > 1424), []);
});

test('the margin wires stay put when the page scrolls', () => {
    const ui = pageOn({ width: 1440, height: 900 }, column());
    const drawing = () => backdrop(ui).children[0].children.map(path => path.getAttribute('d'));
    assert.ok(ui.settle());
    const before = drawing();
    ui.scrollTo(400);
    assert.ok(ui.settle());
    assert.deepEqual(drawing(), before);
});

test('a column with no margin beside it gets no wires', () => {
    assert.equal(backdrop(pageOn({ width: 1440, height: 900 }, column(0, 1440))), undefined);
});

test('only margin wires under a mouse or trackpad look for WebGL, once a page', () => {
    const probes = ui => ui.created.filter(tag => tag === 'canvas').length;
    assert.equal(probes(pageOn({ width: 1440, height: 900, fine: true }, column())), 1);
    assert.equal(probes(pageOn({ width: 1440, height: 900 }, column())), 0);
    assert.equal(probes(pageOn({ width: 800, fine: true }, column(0, 800))), 0);
});

test('a narrow screen draws no wire behind the page', () => {
    assert.equal(backdrop(pageOn({ width: 800 }, column(0, 800))), undefined);
});

test('a progress bar that has no size waits and is drawn once it has one', () => {
    const fill = new FakeElement('div', { class: 'progress-bar', 'aria-valuenow': '3', 'aria-valuemin': '0', 'aria-valuemax': '5' });
    const bar = new FakeElement('div', { class: 'progress' });
    bar.append(fill);
    const ui = page(bar);
    assert.equal(drawnBow(bar), undefined);
    assert.ok(ui.observers.watched.has(bar));

    bar.box = { width: 200, height: 18 };
    ui.observers.resize([{ target: bar }]);

    assert.ok(drawnBow(bar));
    assert.equal(ui.observers.watched.has(bar), false);
});

test('a done task runs its thread through every line of a title that wraps', () => {
    const item = new FakeElement('li', { 'data-thread': 'todo', 'data-thread-key': 'profile', 'data-thread-state': 'done' }, { width: 300, height: 60 });
    const mark = new FakeElement('div', { 'data-thread-part': 'mark' }, { width: 52, height: 24 });
    const title = new FakeElement('strong', { 'data-thread-part': 'title' }, {
        width: 120,
        height: 44,
        rects: [
            { left: 0, top: 0, right: 120, width: 120, height: 20 },
            { left: -40, top: 24, right: 60, width: 100, height: 20 },
        ],
    });
    item.append(mark);
    item.append(title);
    page(item);

    const strike = line(title);
    assert.equal(strike.match(/M/g).length, 2);
    assert.deepEqual([...new Set(heights(strike.split('M')[1]))], [11.2]);
});

// The pinned bar: a header holding the row of words, 120 px tall like the two-row bar on a phone.
const bar = (...inside) => {
    const header = new FakeElement('header', {}, { width: 375, height: 120 });
    header.append(new FakeElement('div', { class: 'navbar-links' }, { width: 375, height: 40 }));
    inside.forEach(el => header.append(el));
    return header;
};
const tucked = header => header.hasAttribute('data-nav-tucked');

test('on a phone, scrolling down tucks the logo row and scrolling up or the top of the page brings it back', () => {
    const header = bar();
    const ui = pageOn({ phone: true }, header);
    ui.settle();

    ui.scrollTo(300);
    assert.ok(tucked(header), 'down past the bar');
    ui.scrollTo(296);
    assert.ok(tucked(header), 'a nudge smaller than a clear direction changes nothing');
    ui.scrollTo(250);
    assert.ok(!tucked(header), 'up');
    ui.scrollTo(600);
    assert.ok(tucked(header), 'down again');
    ui.scrollTo(50);
    assert.ok(!tucked(header), 'the top of the page');
});

test('an open menu of the bar keeps it whole while the page scrolls down', () => {
    const header = bar(new FakeElement('button', { 'aria-expanded': 'true' }));
    const ui = pageOn({ phone: true }, header);
    ui.settle();

    ui.scrollTo(300);
    ui.scrollTo(600);
    assert.ok(!tucked(header));
});

test('a one-row bar on a wide screen never tucks', () => {
    const header = bar();
    const ui = page(header);
    ui.settle();

    ui.scrollTo(300);
    ui.scrollTo(600);
    assert.ok(!tucked(header));
});

// The logo: an image inside the brand link, on the navigation bar.
const brand = () => {
    const link = new FakeElement('a', { class: 'navbar-brand' });
    link.append(new FakeElement('img', { src: '/img/logo.svg' }, { width: 44, height: 44 }));
    return link;
};
const angle = img => Number((img.style.transform || 'rotate(0rad)').match(/rotate\((-?[\d.e-]+)rad\)/)[1]);

test('the logo spins counterclockwise under the pointer and swings back to rest upright when it leaves', () => {
    const link = brand();
    const logo = link.querySelector('img');
    const ui = page(link);
    ui.settle();

    link.fire('mouseenter');
    ui.run(30);
    const spun = angle(logo);
    ui.run(30);
    assert.ok(spun < 0, 'counterclockwise');
    assert.ok(angle(logo) < spun, 'it keeps spinning while the pointer stays');

    link.fire('mouseleave');
    const turns = [];
    let before = angle(logo);
    for (let i = 0; i < 200 && logo.style.transform; i++) {
        ui.run(1);
        const now = angle(logo);
        turns.push(Math.sign(now - before));
        before = now;
    }
    const reversals = turns.filter((t, i) => i > 0 && t !== 0 && turns[i - 1] !== 0 && t !== turns[i - 1]).length;
    assert.ok(reversals >= 2, 'it rocks back and forth on its way to rest');
    assert.ok(ui.settle(), 'the swing comes to rest by itself');
    assert.equal(logo.style.transform, '', 'at rest it hangs upright with no turn left');
});
