const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const view = fs.readFileSync(path.resolve(__dirname,
    '../../../src/Sections/Humans.Shifts/Views/Shifts/Index.cshtml'), 'utf8');
const start = view.indexOf('// The day control');
const script = view.slice(start, view.indexOf("document.querySelectorAll('.shifts-toast-container", start));

function load(selects) {
    const visited = [];
    vm.runInNewContext(script, {
        document: { querySelectorAll: selector => selector === '[data-shifts-day-filter]' ? selects : [] },
        window: { location: { assign: url => visited.push(url) } },
    });
    return visited;
}

function select(value) {
    const handlers = {};
    return {
        value,
        addEventListener: (name, handler) => handlers[name] = handler,
        change() { handlers.change(); },
    };
}

test('choosing a phase or a day opens the option link, which keeps the other filters', () => {
    const control = select('/Shifts?departmentId=d1&sort=urgency&tags%5B0%5D=t1&period=Build');
    const visited = load([control]);

    control.change();
    control.value = '/Shifts?departmentId=d1&sort=urgency&tags%5B0%5D=t1&day=2026-07-03';
    control.change();

    assert.deepEqual(visited, [
        '/Shifts?departmentId=d1&sort=urgency&tags%5B0%5D=t1&period=Build',
        '/Shifts?departmentId=d1&sort=urgency&tags%5B0%5D=t1&day=2026-07-03',
    ]);
});
