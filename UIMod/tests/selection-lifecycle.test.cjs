const assert = require('node:assert/strict');
const test = require('node:test');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const ts = require('typescript');

// Exercise the actual entry component; the host supplies hooks, bindings and virtual time.
function mountUI() {
    let now = 0, nextTimer = 0, cursor = 0, component;
    const timers = new Map(), hooks = [], effects = [], listeners = new Set(), calls = [];
    const selected = { value: { index: 0, version: 0 }, subscribe(fn) {
        listeners.add(fn);
        return { dispose() { listeners.delete(fn); } };
    }};
    const addTimer = (fn, delay, repeat) => {
        const id = ++nextTimer;
        timers.set(id, { fn, time: now + delay, repeat });
        return id;
    };
    const react = {
        createElement: (type, props, ...children) => ({ type, props, children }),
        useState(initial) {
            const i = cursor++;
            if (!(i in hooks)) hooks[i] = initial;
            return [hooks[i], value => { hooks[i] = typeof value === 'function' ? value(hooks[i]) : value; }];
        },
        useRef(initial) { const [ref] = react.useState({ current: initial }); return ref; },
        useEffect(fn, deps) {
            const i = cursor++;
            const old = hooks[i];
            if (!old || !deps || deps.some((value, j) => value !== old.deps[j])) {
                effects.push(() => {
                    old?.cleanup?.();
                    hooks[i] = { deps, cleanup: fn() };
                });
            }
        },
    };
    let actionsVisible = false;
    const createActions = () => ({ children: [], querySelector(selector) {
        return selector === 'div.fpc-injected-div' ? this.children[0] ?? null : null;
    }, appendChild(child) { this.children.push(child); child.parentNode = this; },
    insertBefore(child) { this.appendChild(child); },
    removeChild(child) { this.children = this.children.filter(item => item !== child); child.parentNode = null; }});
    let actions = createActions();
    const document = {
        querySelector: selector => selector === '.actions-section_X1x' && actionsVisible ? actions : null,
        querySelectorAll: () => [], getElementById: () => null,
        createElement: () => ({ parentNode: null, className: '', style: {} }),
    };
    const bindings = { selectedEntity$: selected, middleSections$: { value: [] }, titleSection$: { value: { name: 'Citizen' } } };
    const api = { bindValue: () => ({ value: false }), useValue: binding => binding.value,
        trigger: (...args) => calls.push(args) };
    const requireMock = name => {
        if (name === 'react') return react;
        if (name === 'react-dom') return {
            render(content, root) { root.content = content; },
            unmountComponentAtNode(root) { root.content = null; },
        };
        if (name === 'cs2/api') return api;
        if (name === 'cs2/bindings') return { selectedInfo: bindings };
        if (name === 'cs2/l10n') return { useLocalization: () => ({ translate: key => key }) };
        if (name === '../types/internal') return { VanillaComponentsResolver: { instance: { DescriptionTooltip() {} } } };
        if (name === 'cohtml/cohtml') return { trigger() {} };
        return () => null;
    };
    const source = fs.readFileSync(path.join(__dirname, '../src/index.tsx'), 'utf8');
    const compiled = ts.transpileModule(source, { compilerOptions: {
        jsx: ts.JsxEmit.React, module: ts.ModuleKind.CommonJS, esModuleInterop: true,
        target: ts.ScriptTarget.ES2020,
    }}).outputText;
    const context = { exports: {}, require: requireMock, document, window: {}, console: { log() {} },
        requestAnimationFrame: fn => addTimer(fn, 1, 0), cancelAnimationFrame: id => timers.delete(id),
        setInterval: (fn, delay) => addTimer(fn, delay, delay), clearInterval: id => timers.delete(id),
        setTimeout: (fn, delay) => addTimer(fn, delay, 0), clearTimeout: id => timers.delete(id) };
    vm.runInNewContext(compiled, context);
    const register = context.exports.default;
    register({ append(name, value) { if (name === 'GameTopRight') component = value; }, extend() {} });
    const render = () => { cursor = 0; component(); while (effects.length) effects.shift()(); };
    const select = index => {
        selected.value = { index, version: 1 };
        for (const listener of [...listeners]) listener(selected.value);
    };
    const advance = duration => {
        const target = now + duration;
        while (true) {
            const next = [...timers].filter(([, timer]) => timer.time <= target).sort((a, b) => a[1].time - b[1].time)[0];
            if (!next) break;
            const [id, timer] = next;
            now = timer.time;
            if (timer.repeat) timer.time += timer.repeat; else timers.delete(id);
            timer.fn();
        }
        now = target;
    };
    const unmount = () => { for (const hook of hooks) hook?.cleanup?.(); };
    render();
    return { render, select, advance, unmount, listeners, calls, timers,
        get actions() { return actions; },
        replaceActions() { actions = createActions(); actionsVisible = true; },
        showActions() { actionsVisible = true; } };
}

test('rerenders keep a single selected-entity listener and dispose it on unmount', () => {
    const ui = mountUI();
    ui.render(); ui.render();
    assert.equal(ui.listeners.size, 1);
    ui.calls.length = 0;
    ui.select(42);
    assert.equal(ui.calls.filter(call => call[1] === 'SelectedEntity').length, 1);
    ui.unmount();
    assert.equal(ui.listeners.size, 0);
    ui.advance(10);
    assert.equal(ui.timers.size, 0);
});

test('an old selection deadline cannot cancel a newer selection poll', () => {
    const ui = mountUI();
    ui.select(1); ui.advance(4500);
    ui.select(2); ui.advance(600);
    ui.showActions(); ui.advance(200);
    assert.equal(ui.actions.children.length, 1);
    ui.advance(5000);
    assert.equal(ui.timers.size, 0);
});

test('clearing selection cancels polling and does not inject a stale follow button', () => {
    const ui = mountUI();
    ui.select(42); ui.select(0);
    ui.showActions(); ui.advance(6000);
    assert.equal(ui.actions.children.length, 0);
    assert.equal(ui.timers.size, 0);
});

for (const renderDelay of [0, 250]) {
    test(`switching vehicles retains Follow when the outgoing panel is replaced after ${renderDelay} ms`, () => {
        const ui = mountUI();
        ui.showActions(); ui.select(1); ui.advance(6000);
        assert.equal(ui.actions.children.length, 1);

        // Binding listeners run before React replaces the entity-keyed actions panel.
        ui.select(2); ui.advance(renderDelay);
        const outgoing = ui.actions;
        const oldButton = outgoing.children[0];
        ui.replaceActions(); ui.advance(200);
        assert.equal(ui.actions.children.length, 1, 'replacement panel needs a Follow button');
        assert.equal(outgoing.children.length, 0, 'release the detached button container');
        assert.equal(oldButton.content, null, 'unmount the old React root');
        ui.advance(6000);
        assert.equal(ui.actions.children.length, 1, 'do not duplicate the button while retrying');
        assert.equal(ui.timers.size, 0, 'stop retrying after the bounded selection window');
    });
}

for (const finish of ['clear', 'unmount']) {
    test(`${finish} cancels retries after an immediate injection`, () => {
        const ui = mountUI();
        ui.showActions(); ui.select(1);
        assert.equal(ui.actions.children.length, 1);
        if (finish === 'clear') ui.select(0); else ui.unmount();
        assert.equal(ui.actions.children.length, 0);
        ui.replaceActions(); ui.advance(6000);
        assert.equal(ui.actions.children.length, 0, 'cancelled selection must not reappear');
        assert.equal(ui.timers.size, 0);
    });
}
