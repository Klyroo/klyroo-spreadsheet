// Run with: node --test tests/js/*.test.mjs
// The grid keyboard mode of the review table (KeyboardNavigation="Grid"). The DOM is a minimal stand-in: a root, the review table, the pager
// and the few selectors the script uses. What .NET does (open the editor on a click, close it on a commit, change the page) is done by the test,
// then the mutation observer is run, as the browser runs it after Blazor applies a render.
import test from 'node:test';
import assert from 'node:assert/strict';

// Matches the simple selectors the script asks for: "tag", "[attr]", "[attr=value]", "tag[attr]", lists of them separated by commas.
function hasAll(element, attributes) {
    for (const [, name, value] of attributes.matchAll(/\[([^=\]]+)(?:=([^\]]*))?\]/g)) {
        if (!element.hasAttribute(name)) return false;
        if (value !== undefined && element.getAttribute(name) !== value.replace(/"/g, '')) return false;
    }
    return true;
}

function matches(element, selector) {
    return selector.split(',').some(part => {
        const m = /^([a-z]*)((?:\[[^\]]+\])*)$/i.exec(part.trim());
        if (!m) throw new Error(`The stand-in DOM cannot match ${part}`);
        if (m[1] && m[1].toLowerCase() !== element.tagName.toLowerCase()) return false;
        return hasAll(element, m[2]);
    });
}

let observers = [];
globalThis.MutationObserver = class {
    constructor(callback) { this.callback = callback; }
    observe() { observers.push(this.callback); }
};
// Runs the observers, as the browser does after a render.
const rendered = () => observers.forEach(callback => callback([]));

const documentListeners = {};
const body = { tagName: 'BODY', isConnected: true };

globalThis.Element = class Element {
    constructor(tagName, attributes = {}, text = '') {
        this.tagName = tagName.toUpperCase();
        this.attributes = new Map(Object.entries(attributes));
        this.children = [];
        this.parentElement = null;
        this.listeners = {};
        this.disabled = false;
        this.text = text;
        this.value = '';
    }

    append(...children) {
        for (const child of children) {
            child.parentElement = this;
            this.children.push(child);
        }
        return this;
    }

    replaceWith(other) {
        const parent = this.parentElement;
        parent.children[parent.children.indexOf(this)] = other;
        other.parentElement = parent;
        this.parentElement = null;
        if (document.activeElement === this) document.activeElement = body;
    }

    remove() {
        const parent = this.parentElement;
        parent.children.splice(parent.children.indexOf(this), 1);
        this.parentElement = null;
        if (this.contains(document.activeElement)) document.activeElement = body;
    }

    get isConnected() {
        let e = this;
        while (e.parentElement) e = e.parentElement;
        return e === body;
    }

    get textContent() { return this.text + this.children.map(c => c.textContent).join(''); }

    getAttribute(name) { return this.attributes.has(name) ? this.attributes.get(name) : null; }

    setAttribute(name, value) { this.attributes.set(name, String(value)); }

    removeAttribute(name) { this.attributes.delete(name); }

    hasAttribute(name) { return this.attributes.has(name); }

    matches(selector) { return matches(this, selector); }

    closest(selector) {
        for (let e = this; e instanceof Element; e = e.parentElement) if (matches(e, selector)) return e;
        return null;
    }

    contains(other) {
        for (let e = other; e; e = e.parentElement) if (e === this) return true;
        return false;
    }

    *descendants() {
        for (const child of this.children) {
            yield child;
            yield* child.descendants();
        }
    }

    querySelector(selector) { return this.querySelectorAll(selector)[0] ?? null; }

    querySelectorAll(selector) { return [...this.descendants()].filter(e => matches(e, selector)); }

    addEventListener(type, listener) { (this.listeners[type] ??= []).push(listener); }

    dispatchEvent(event) {
        for (let e = this; e instanceof Element; e = e.parentElement) for (const listener of e.listeners[event.type] ?? []) listener({ ...event, type: event.type, target: this });
    }

    getBoundingClientRect() { return { height: 40 }; }

    focus() {
        const previous = document.activeElement;
        document.activeElement = this;
        for (let e = this; e instanceof Element; e = e.parentElement) for (const listener of e.listeners.focusin ?? []) listener({ target: this, relatedTarget: previous });
    }

    click() { this.onclick?.(); }

    setSelectionRange(start, end) { this.selection = [start, end]; }

    get rows() { return [...this.descendants()].filter(e => e.tagName === 'TR'); }

    get cells() { return this.children.filter(e => e.tagName === 'TD' || e.tagName === 'TH'); }

    get cellIndex() { return this.parentElement.cells.indexOf(this); }
};

globalThis.document = {
    activeElement: body,
    body,
    addEventListener(type, listener) { (documentListeners[type] ??= []).push(listener); },
};
globalThis.innerHeight = 200;  // five rows of 40 px: a screen is four rows
globalThis.getComputedStyle = element => ({ direction: element.getAttribute('dir') === 'rtl' ? 'rtl' : 'ltr' });

const { gridMove, gridTyped, gridComposing, gridNavigation } = await import('../../src/Klyroo.Spreadsheet/wwwroot/klyroo-spreadsheet.js');

const TRIGGER = 'button[data-slot=spreadsheet-cell-trigger]';

// A review table like KlySpreadsheetImport renders it: the check box, the row number, the status, then one cell per field (`fields` of them),
// for the rows `values` (one array of texts per row). Clicking a value opens its editor, like StartCellEdit.
function review({ values = [['Ada', '36'], ['Bob', '41'], ['Cy', '29']], page = 1, pages = 3, dir = null, plain = false } = {}) {
    observers = [];
    const root = new Element('div', { 'data-slot': 'spreadsheet-import' });
    root.parentElement = body;
    const table = new Element('table', { ...(plain ? {} : { role: 'grid', 'data-kly-grid': 'true' }), ...(dir ? { dir } : {}) });
    const fields = values[0]?.length ?? 2;
    const head = new Element('tr').append(
        new Element('th').append(new Element('input', { type: 'checkbox', tabindex: '-1' })),
        new Element('th', {}, 'Row'),
        new Element('th', {}, 'Status'),
        ...Array.from({ length: fields }, (_, i) => new Element('th', {}, `Field ${i}`)));
    const tbody = new Element('tbody');
    const pager = new Element('nav');
    const status = new Element('span', { 'data-slot': 'spreadsheet-pager-status' }, `${page} / ${pages}`);
    const prev = new Element('button', { 'data-slot': 'spreadsheet-pager-prev' });
    const next = new Element('button', { 'data-slot': 'spreadsheet-pager-next' });
    pager.append(prev, status, next);
    const grid = { root, table, tbody, status, prev, next, clicks: [] };
    grid.fill = (rowsValues, number) => {
        if (tbody.contains(document.activeElement)) document.activeElement = body;
        tbody.children.forEach(r => (r.parentElement = null));
        tbody.children = [];
        rowsValues.forEach((texts, i) => tbody.append(grid.row(texts, number + i)));
        prev.disabled = number === 0;
    };
    grid.row = (texts, index) => new Element('tr', { 'data-slot': 'spreadsheet-row', 'data-index': String(index) }).append(
        new Element('td').append(new Element('input', { type: 'checkbox', tabindex: '-1' })),
        new Element('td').append(new Element('button', { tabindex: '-1', 'data-slot': 'spreadsheet-inspect-button' }, `#${index + 2}`)),
        new Element('td').append(new Element('span', {}, 'Valid')),
        ...texts.map(text => new Element('td', { 'data-slot': 'spreadsheet-cell' }).append(grid.trigger(text))));
    grid.trigger = text => {
        const button = new Element('button', { tabindex: '-1', 'data-slot': 'spreadsheet-cell-trigger' }, text);
        // StartCellEdit: the editor replaces the button at the next render, a round trip later on Blazor Server.
        button.onclick = () => {
            grid.clicks.push(text);
            grid.later = () => open(button, text);
        };
        return button;
    };
    const open = (button, text) => {
            const editor = new Element('input', { type: 'text', 'data-slot': 'spreadsheet-cell-editor' });
            editor.value = text;
            editor.addEventListener('input', e => (grid.typed = e.target.value));
            button.replaceWith(editor);
    };
    // What .NET renders after a commit or a cancel: the editor gives way to the button of the value.
    grid.close = text => {
        const editor = table.querySelector('[data-slot=spreadsheet-cell-editor]');
        editor.replaceWith(grid.trigger(text ?? editor.value));
    };
    // A render of .NET: the editor asked for opens, then the browser runs the observers.
    grid.render = () => {
        grid.later?.();
        grid.later = null;
        rendered();
    };
    grid.fill(values, (page - 1) * values.length);
    table.append(new Element('thead').append(head), tbody);
    root.append(table, pager);
    gridNavigation(root);
    return grid;
}

const cell = (grid, row, col) => grid.table.rows[row].cells[col];
const editorOf = grid => grid.table.querySelector('[data-slot=spreadsheet-cell-editor]');

function press(grid, key, extra = {}, target = document.activeElement) {
    const event = {
        key, target, defaultPrevented: false, propagationStopped: false,
        preventDefault() { this.defaultPrevented = true; },
        stopPropagation() { this.propagationStopped = true; },
        ...extra,
    };
    for (const listener of grid.root.listeners.keydown ?? []) listener(event);
    return event;
}

test('gridMove moves between cells and stops at the edges', () => {
    assert.deepEqual(gridMove('ArrowRight', { row: 2, col: 0 }, { rows: 5, cols: 3 }), { row: 2, col: 1 });
    assert.deepEqual(gridMove('ArrowRight', { row: 2, col: 2 }, { rows: 5, cols: 3 }), { row: 2, col: 2 });
    assert.deepEqual(gridMove('ArrowLeft', { row: 2, col: 0 }, { rows: 5, cols: 3 }, { rtl: true }), { row: 2, col: 1 });
    assert.deepEqual(gridMove('ArrowUp', { row: 1, col: 1 }, { rows: 5, cols: 3 }), { row: 1, col: 1 });
    assert.deepEqual(gridMove('End', { row: 3, col: 0 }, { rows: 9, cols: 4 }, { ctrlKey: true }), { row: 9, col: 3 });
    assert.deepEqual(gridMove('PageDown', { row: 2, col: 1 }, { rows: 100, cols: 3, page: 10 }), { row: 12, col: 1 });
    assert.equal(gridMove('a', { row: 2, col: 0 }, { rows: 5, cols: 3 }), null);
});

test('gridTyped tells the keys that type into a cell', () => {
    assert.equal(gridTyped({ key: 'a' }), 'a');
    assert.equal(gridTyped({ key: 'A', shiftKey: true }), 'A');
    assert.equal(gridTyped({ key: '€', ctrlKey: true, altKey: true }), '€');   // AltGr on Windows
    assert.equal(gridTyped({ key: '😀' }), '😀');
    assert.equal(gridTyped({ key: 'Backspace' }), '');
    assert.equal(gridTyped({ key: 'c', ctrlKey: true }), null);
    assert.equal(gridTyped({ key: 'v', metaKey: true }), null);
    assert.equal(gridTyped({ key: 'x', altKey: true }), null);
    assert.equal(gridTyped({ key: ' ' }), null);
    assert.equal(gridTyped({ key: 'Enter' }), null);
    assert.equal(gridTyped({ key: 'ArrowDown' }), null);
    assert.equal(gridTyped({ key: 'a', isComposing: true }), null);
});

test(' the keys of an input method or a dead key in progress', () => {
    assert.equal(gridComposing({ key: 'a', isComposing: true }), true);
    assert.equal(gridComposing({ key: 'Enter', isComposing: true }), true);
    assert.equal(gridComposing({ key: 'Enter', keyCode: 229 }), true);           // Safari: the composition ended before this keydown
    assert.equal(gridComposing({ key: 'Process', keyCode: 229 }), true);
    assert.equal(gridComposing({ key: 'Process' }), true);
    assert.equal(gridComposing({ key: 'Enter', keyCode: 13 }), false);
    assert.equal(gridComposing({ key: 'Dead', keyCode: 219 }), false);          // a dead key alone: nothing to compose yet
    assert.equal(gridTyped({ key: 'Dead' }), null);
    assert.equal(gridTyped({ key: 'Dead', altKey: true }), null);                // Option+E on a Mac
    assert.equal(gridTyped({ key: 'ê' }), 'ê');                                  // the letter the dead key made
    assert.equal(gridTyped({ key: 'k', keyCode: 229 }), null);
    assert.equal(gridTyped({ key: 'Process', keyCode: 229 }), null);
});

test('one element is in the Tab order, and the arrows move it from control to control, or to the cell when it has none', () => {
    const grid = review();
    const all = grid.table.querySelectorAll('[tabindex="0"]');
    assert.deepEqual(all, [cell(grid, 0, 0).children[0]]);       // the check box of the header

    cell(grid, 0, 0).children[0].focus();
    assert.equal(press(grid, 'ArrowDown').defaultPrevented, true);
    assert.equal(document.activeElement, cell(grid, 1, 0).children[0]);
    press(grid, 'ArrowRight');
    assert.equal(document.activeElement, cell(grid, 1, 1).children[0]);  // the row number button
    press(grid, 'ArrowRight');
    assert.equal(document.activeElement, cell(grid, 1, 2));              // the status: the cell itself
    press(grid, 'ArrowRight');
    assert.equal(document.activeElement, cell(grid, 1, 3).children[0]);  // the value
    assert.equal(grid.table.querySelectorAll('[data-kly-grid-cell]').length, 1);
    assert.equal(cell(grid, 0, 0).children[0].getAttribute('tabindex'), '-1');

    press(grid, 'End', { ctrlKey: true });
    assert.equal(document.activeElement, cell(grid, 3, 4).children[0]);
    press(grid, 'Home');
    assert.equal(document.activeElement, cell(grid, 3, 0).children[0]);
    press(grid, 'Home', { ctrlKey: true });
    assert.equal(document.activeElement, cell(grid, 0, 0).children[0]);
});

test('a disabled value is skipped for its cell, and right to left swaps the arrows', () => {
    const grid = review({ dir: 'rtl' });
    cell(grid, 1, 3).children[0].disabled = true;
    cell(grid, 1, 2).focus();
    press(grid, 'ArrowLeft');
    assert.equal(document.activeElement, cell(grid, 1, 3));
    press(grid, 'ArrowRight');
    assert.equal(document.activeElement, cell(grid, 1, 2));
});

test('keys with Alt or Meta, Ctrl with another key, and Space are left to the browser', () => {
    const grid = review();
    cell(grid, 1, 0).children[0].focus();
    assert.equal(press(grid, 'ArrowDown', { altKey: true }).defaultPrevented, false);
    assert.equal(press(grid, 'c', { ctrlKey: true }).defaultPrevented, false);
    assert.equal(press(grid, ' ').defaultPrevented, false);              // Space ticks the check box
    assert.equal(press(grid, 'q').defaultPrevented, false);              // nothing to edit in this cell
    assert.equal(document.activeElement, cell(grid, 1, 0).children[0]);
});

test('Enter or F2 opens the editor with the value, the caret at its end', () => {
    for (const key of ['Enter', 'F2']) {
        const grid = review();
        cell(grid, 1, 3).children[0].focus();
        assert.equal(press(grid, key).defaultPrevented, true);
        assert.deepEqual(grid.clicks, ['Ada']);
        grid.render();
        const editor = editorOf(grid);
        assert.equal(document.activeElement, editor);
        assert.equal(editor.value, 'Ada');
        assert.deepEqual(editor.selection, [3, 3]);
        assert.equal(grid.typed, undefined);                            // nothing was typed
    }
});

test('typing starts editing with the typed characters, those typed before the editor appears included', () => {
    const grid = review();
    cell(grid, 1, 4).children[0].focus();
    assert.equal(press(grid, '4').defaultPrevented, true);
    // A round trip later: the button still has the focus and takes the next keys.
    press(grid, '2');
    press(grid, '9');
    press(grid, 'Backspace');
    press(grid, '0');
    assert.deepEqual(grid.clicks, ['36']);                              // the editor was asked for once
    grid.render();
    assert.equal(editorOf(grid).value, '420');
    assert.equal(grid.typed, '420');                                    // .NET is told with an input event
    assert.equal(document.activeElement, editorOf(grid));
});

test('Backspace opens the editor empty', () => {
    const grid = review();
    cell(grid, 2, 3).children[0].focus();
    press(grid, 'Backspace');
    grid.render();
    assert.equal(editorOf(grid).value, '');
    assert.equal(grid.typed, '');
});

test('in the editor, Enter commits and moves down, Shift+Enter up, Tab right, Shift+Tab left, Escape stays', () => {
    const cases = [
        [{ key: 'Enter' }, [3, 3]],
        [{ key: 'Enter', shiftKey: true }, [1, 3]],
        [{ key: 'Tab' }, [2, 4]],
        [{ key: 'Tab', shiftKey: true }, [2, 2]],
        [{ key: 'Escape' }, [2, 3]],
    ];
    for (const [{ key, ...extra }, [row, col]] of cases) {
        const grid = review();
        cell(grid, 2, 3).children[0].focus();
        press(grid, 'Enter');
        grid.render();
        const editor = editorOf(grid);
        const event = press(grid, key, extra, editor);
        // Tab must not leave the grid, and Enter must not activate the value the focus lands on after the commit; Escape is .NET's alone.
        assert.equal(event.defaultPrevented, key !== 'Escape', key);
        grid.render();                                                     // the editor is still open: nothing moves yet
        assert.equal(document.activeElement, editor);
        grid.close();                                                   // .NET commits (or cancels) and renders
        grid.render();
        const target = cell(grid, row, col);
        assert.equal(document.activeElement, target.querySelector('button,input') ?? target, `${key} ${JSON.stringify(extra)}`);
        assert.equal(document.activeElement.getAttribute('tabindex'), '0');
    }
});

test('Enter on the first row and Tab on the last column stay in the grid', () => {
    const grid = review();
    cell(grid, 1, 4).children[0].focus();
    press(grid, 'Enter');
    grid.render();
    press(grid, 'Tab', {}, editorOf(grid));
    grid.close();
    grid.render();
    assert.equal(document.activeElement, cell(grid, 1, 4).children[0]);

    press(grid, 'Enter');
    grid.render();
    press(grid, 'Enter', { shiftKey: true }, editorOf(grid));
    grid.close();
    grid.render();
    assert.equal(document.activeElement, cell(grid, 1, 4).children[0]);  // not the header
});

test('when the edited row leaves the rows shown, the focus stays at its place, on the row that took it', () => {
    const grid = review();
    cell(grid, 1, 3).children[0].focus();
    press(grid, 'Enter');
    grid.render();
    press(grid, 'Enter', {}, editorOf(grid));
    // Fixed under the "with errors" filter: the row is gone, the others move up.
    grid.fill([['Bob', '41'], ['Cy', '29']], 1);
    grid.render();
    assert.equal(document.activeElement, cell(grid, 1, 3).children[0]);
    assert.equal(cell(grid, 1, 3).children[0].textContent, 'Bob');
});

test('PageDown from the last row shows the next page and lands on its first row; PageUp from the first row, the previous page and its last row', () => {
    const grid = review({ page: 2 });
    cell(grid, 3, 4).children[0].focus();
    assert.equal(press(grid, 'PageDown').defaultPrevented, true);
    let clicked = 0;
    grid.next.onclick = () => clicked++;
    press(grid, 'PageDown');
    assert.equal(clicked, 1);
    grid.render();                                                         // a render that does not change the page moves nothing
    assert.equal(document.activeElement, cell(grid, 3, 4).children[0]);
    grid.fill([['Dee', '50'], ['Eve', '51'], ['Fay', '52']], 6);
    grid.status.text = '3 / 3';
    grid.render();
    assert.equal(document.activeElement, cell(grid, 1, 4).children[0]);
    assert.equal(document.activeElement.textContent, '50');

    grid.prev.onclick = () => clicked++;
    press(grid, 'PageUp');
    assert.equal(clicked, 2);
    grid.fill([['Ada', '36'], ['Bob', '41'], ['Cy', '29']], 3);
    grid.status.text = '2 / 3';
    grid.render();
    assert.equal(document.activeElement, cell(grid, 3, 4).children[0]);
});

test('PageDown inside a page moves by a screen of rows, and stays on the last page', () => {
    const values = Array.from({ length: 10 }, (_, i) => [`P${i}`, String(i)]);
    const grid = review({ values, page: 3, pages: 3 });
    grid.next.disabled = true;
    cell(grid, 1, 3).children[0].focus();
    press(grid, 'PageDown');
    assert.equal(document.activeElement, cell(grid, 5, 3).children[0]);  // innerHeight 200 / 40 px - 1 = 4 rows
    press(grid, 'PageDown');
    press(grid, 'PageDown');
    assert.equal(document.activeElement, cell(grid, 10, 3).children[0]);
    assert.equal(press(grid, 'PageDown').defaultPrevented, true);        // nothing after the last page
    assert.equal(document.activeElement, cell(grid, 10, 3).children[0]);
});

test('a focus lost to a render comes back to the same place; a click elsewhere is left alone', () => {
    const grid = review();
    cell(grid, 3, 1).children[0].focus();
    // The row is left out and the filter hides it: its elements are gone.
    grid.fill([['Ada', '36'], ['Bob', '41']], 0);
    assert.equal(document.activeElement, body);
    grid.render();
    assert.equal(document.activeElement, cell(grid, 2, 1).children[0]);  // the nearest place

    documentListeners.pointerdown.forEach(l => l({ target: body }));
    document.activeElement = body;
    grid.fill([['Ada', '36']], 0);
    grid.render();
    assert.equal(document.activeElement, body);
    // The Tab stop is still in the grid.
    assert.equal(grid.table.querySelectorAll('[data-kly-grid-cell]').length, 1);
});

test('the Tab stop moves to its cell when its control is disabled, and to the place it had when it is removed', () => {
    const grid = review();
    const value = cell(grid, 2, 3).children[0];
    value.focus();
    press(grid, 'ArrowUp');
    press(grid, 'ArrowDown');
    document.activeElement = body;                                      // focus elsewhere, outside a render
    documentListeners.pointerdown.forEach(l => l({ target: body }));
    value.disabled = true;
    grid.render();
    assert.equal(cell(grid, 2, 3).getAttribute('tabindex'), '0');
    assert.equal(grid.table.querySelectorAll('[data-kly-grid-cell]').length, 1);
    assert.equal(document.activeElement, body);
});

test('keys typed in the editor are its own, and a focus outside the table is not followed', () => {
    const grid = review();
    cell(grid, 1, 3).children[0].focus();
    press(grid, 'Enter');
    grid.render();
    assert.equal(press(grid, 'ArrowDown', {}, editorOf(grid)).defaultPrevented, false);
    assert.equal(press(grid, 'Home', {}, editorOf(grid)).defaultPrevented, false);
    assert.equal(press(grid, 'ArrowDown', {}, grid.next).defaultPrevented, false);
});

test('starting twice on the same root listens once', () => {
    const grid = review();
    gridNavigation(grid.root);
    assert.equal(grid.root.listeners.keydown.length, 1);
});

test('the Enter that confirms an input method composition in the editor neither commits nor moves, and does not reach .NET', () => {
    for (const extra of [{ isComposing: true }, { keyCode: 229 }]) {
        const grid = review();
        cell(grid, 2, 3).children[0].focus();
        press(grid, 'Enter');
        grid.render();
        const editor = editorOf(grid);
        const confirm = press(grid, 'Enter', extra, editor);
        assert.equal(confirm.defaultPrevented, false, JSON.stringify(extra));   // the input method confirms the text
        assert.equal(confirm.propagationStopped, true, JSON.stringify(extra));  // the editor's handler in .NET does not commit
        grid.render();
        assert.equal(document.activeElement, editor);

        // The next Enter is the user's: it commits and moves down.
        const commit = press(grid, 'Enter', { keyCode: 13 }, editor);
        assert.equal(commit.defaultPrevented, true);
        assert.equal(commit.propagationStopped, false);
        grid.close();
        grid.render();
        assert.equal(document.activeElement, cell(grid, 3, 3).children[0], JSON.stringify(extra));
    }
});

test('Escape and Tab of a composition in the editor are the input method\'s; other composing keys go on to .NET', () => {
    const grid = review();
    cell(grid, 2, 3).children[0].focus();
    press(grid, 'Enter');
    grid.render();
    const editor = editorOf(grid);
    for (const key of ['Escape', 'Tab']) {
        const event = press(grid, key, { isComposing: true }, editor);
        assert.equal(event.defaultPrevented, false, key);
        assert.equal(event.propagationStopped, true, key);
    }
    const letter = press(grid, 'a', { isComposing: true }, editor);
    assert.equal(letter.propagationStopped, false);
    grid.close();                                                       // a click elsewhere commits, as .NET does on blur
    grid.render();
    assert.equal(document.activeElement, cell(grid, 2, 3).children[0]); // no commit asked the focus to move
});

test('on a cell, the keys of a composition neither move, open the editor nor type', () => {
    const grid = review();
    const value = cell(grid, 2, 3).children[0];
    value.focus();
    for (const [key, extra] of [['Enter', { isComposing: true }], ['ArrowDown', { isComposing: true }], ['Process', { keyCode: 229 }],
        ['k', { keyCode: 229 }], ['F2', { isComposing: true }], ['Backspace', { keyCode: 229 }], ['End', { isComposing: true, ctrlKey: true }]]) {
        const event = press(grid, key, extra);
        assert.equal(event.defaultPrevented, false, key);
        assert.equal(event.propagationStopped, false, key);
        assert.equal(document.activeElement, value, key);
    }
    assert.deepEqual(grid.clicks, []);
});

test('a dead key types nothing, and the letter it makes starts editing, before the editor appears too', () => {
    const grid = review();
    cell(grid, 1, 3).children[0].focus();
    const dead = press(grid, 'Dead', { keyCode: 219 });
    assert.equal(dead.defaultPrevented, false);
    assert.deepEqual(grid.clicks, []);
    assert.equal(document.activeElement, cell(grid, 1, 3).children[0]);
    press(grid, 'ê');
    press(grid, 'Dead', { keyCode: 219 });                              // a round trip later: the button still has the focus
    press(grid, 'é');
    assert.deepEqual(grid.clicks, ['Ada']);
    grid.render();
    assert.equal(editorOf(grid).value, 'êé');
    assert.equal(grid.typed, 'êé');
});

// .NET renders a plain table, starts the keys, then makes the table a grid.
const becomeGrid = grid => {
    grid.table.setAttribute('data-kly-grid', 'true');
    grid.render();
};
const tabStops = grid => grid.table.querySelectorAll('[tabindex=0]');

test('a table that becomes a grid after the start gets its Tab stop then', () => {
    const grid = review({ plain: true });
    assert.equal(tabStops(grid).length, 0);
    assert.equal(press(grid, 'ArrowDown', {}, cell(grid, 1, 3).children[0]).defaultPrevented, false);
    becomeGrid(grid);
    assert.deepEqual(tabStops(grid), [cell(grid, 0, 0).children[0]]);
    assert.equal(document.activeElement === grid.table, false);
});

test('a table that becomes a grid under the focus keeps the focused cell as its Tab stop', () => {
    const grid = review({ plain: true });
    const value = cell(grid, 2, 3).children[0];
    value.focus();
    becomeGrid(grid);
    assert.deepEqual(tabStops(grid), [value]);
    assert.equal(document.activeElement, value);
    press(grid, 'ArrowDown');
    assert.equal(document.activeElement, cell(grid, 3, 3).children[0]);
});
