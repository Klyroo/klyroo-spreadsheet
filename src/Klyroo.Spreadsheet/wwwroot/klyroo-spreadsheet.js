// Browser helpers of Klyroo.Spreadsheet.

/** Saves `text` as a file named `fileName`, as the browser's download does. */
export function downloadText(fileName, text, mimeType) {
  const url = URL.createObjectURL(new Blob([text], { type: mimeType }));
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.style.display = 'none';
  document.body.appendChild(link);
  link.click();
  link.remove();
  // Revoke after the click has been handled, or some browsers cancel the download.
  setTimeout(() => URL.revokeObjectURL(url), 0);
}

/* Grid keyboard navigation of the review table (KeyboardNavigation="Grid", the default), after the grid mode of KlyDataListTable in Klyroo.Table, with
   the editing keys of a spreadsheet. The table has role=grid and one element at a time is in the Tab order (a roving tabindex): the control
   of a cell (its check box, the button of its row number or of its value) or, when it has none or it is disabled, the cell itself.
   - The arrows move to the next cell, Home and End to the ends of the row (with Ctrl, of the first and last row of the page), PageUp and
     PageDown by a screen of rows and, from the first or the last row of the page, to the previous or next page.
   - On a cell that can be edited, Enter or F2 opens the editor, a printable character opens it with that character, and Backspace opens it
     empty. The characters typed before the editor appears (a round trip on Blazor Server) are kept and put in it.
   - In the editor, Enter commits and moves down (Shift+Enter up), Tab commits and moves right (Shift+Tab left), Escape cancels. .NET does the
     commit; the focus moves once the editor has left the page. If the edited row left the rows shown (fixed under the "with errors" filter),
     the focus stays at its place, where the next row now is.
   - When the focus was in the grid and is lost to a render (a row left out, a page or a filter that changes the rows), it goes back to the
     same place, or the nearest one. A click elsewhere on the page is left alone.
   - The keys of a composition (an input method editor for Chinese, Japanese or Korean, or a dead key) are the input method's: they do not
     move, open or type into a cell, and in the editor the Enter that confirms a conversion and the Escape that cancels it neither commit
     nor cancel the cell (.NET is not told). A dead key types nothing; the accented letter it makes with the next key starts editing.
   Rows and columns are counted by their place in the table: every row of the page is rendered. */
const GRID_EDITOR = '[data-slot=spreadsheet-cell-editor]';
const GRID_TRIGGER = '[data-slot=spreadsheet-cell-trigger]';
// The keys the cell editor commits or cancels on (SpreadsheetCellEditor).
const GRID_EDITOR_KEYS = new Set(['Enter', 'Tab', 'Escape']);

/** Where a key moves the focus: position and result are {row, col}, row from 1 (the header) to bounds.rows, col from 0; null for a key that does not move. */
export function gridMove(key, position, bounds, options) {
  options = options || {};
  const rows = Math.max(1, bounds.rows), last = Math.max(0, bounds.cols - 1), page = Math.max(1, bounds.page || 1);
  let row = Math.min(rows, Math.max(1, position.row)), col = Math.min(last, Math.max(0, position.col));
  const forward = options.rtl ? 'ArrowLeft' : 'ArrowRight', back = options.rtl ? 'ArrowRight' : 'ArrowLeft';
  switch (key) {
    case forward: col = Math.min(last, col + 1); break;
    case back: col = Math.max(0, col - 1); break;
    case 'ArrowDown': row = Math.min(rows, row + 1); break;
    case 'ArrowUp': row = Math.max(1, row - 1); break;
    case 'Home': if (options.ctrlKey) row = 1; col = 0; break;
    case 'End': if (options.ctrlKey) row = rows; col = last; break;
    case 'PageDown': row = Math.min(rows, row + page); break;
    case 'PageUp': row = Math.max(1, row - page); break;
    default: return null;
  }
  return { row, col };
}

/**
 * Whether a key belongs to a composition: one an input method editor (Chinese, Japanese, Korean) or a dead key is making (isComposing), or
 * one an input method took (keyCode 229, key "Process"). Safari ends the composition before the keydown of the Enter that confirms it, so that
 * Enter is told by its keyCode 229 alone.
 */
export function gridComposing(event) {
  return event.isComposing === true || event.keyCode === 229 || event.key === 'Process';
}

/** The text a key types into a cell: the character, '' for Backspace (an empty editor), null for a key that types nothing. AltGr (Ctrl+Alt on Windows) types characters. A dead key ("Dead") types nothing: the letter it makes comes with the next key. */
export function gridTyped(event) {
  if (gridComposing(event) || event.metaKey) return null;
  if (event.ctrlKey !== event.altKey) return null;
  if (event.key === 'Backspace') return event.ctrlKey ? null : '';
  // Space activates the control of the cell (it opens the editor with the value), as on a button.
  if (typeof event.key !== 'string' || event.key === ' ' || [...event.key].length !== 1) return null;
  return event.key;
}

const gridRows = table => [...table.rows].filter(r => r.cells.length > 0);
const gridClamp = (value, low, high) => Math.min(high, Math.max(low, value));

function gridTarget(cell) {
  for (const control of cell.querySelectorAll('button,input')) if (!control.disabled) return control;
  return cell;
}

function gridCellOf(table, element) {
  const cell = element.closest('td,th');
  return cell && cell.closest('table') === table ? cell : null;
}

function gridPosition(table, cell) {
  return { row: gridRows(table).indexOf(cell.parentElement) + 1, col: cell.cellIndex };
}

function gridCellAt(table, position) {
  const rows = gridRows(table);
  if (rows.length === 0) return null;
  const row = rows[gridClamp(position.row, 1, rows.length) - 1];
  return row.cells[gridClamp(position.col, 0, row.cells.length - 1)];
}

function gridMark(table, element) {
  for (const other of table.querySelectorAll('[data-kly-grid-cell]')) {
    if (other === element) continue;
    other.removeAttribute('data-kly-grid-cell');
    other.setAttribute('tabindex', '-1');
  }
  element.setAttribute('tabindex', '0');
  element.setAttribute('data-kly-grid-cell', '');
}

function gridFocus(table, cell) {
  const target = gridTarget(cell);
  gridMark(table, target);
  target.focus();
}

function gridLost() {
  const active = document.activeElement;
  return !active || active === document.body || !active.isConnected;
}

// One element of the grid is in the Tab order: the one marked last, or the control of the cell at the last place, or the first cell. A control
// that became disabled cannot take the focus, so its cell takes its place. A table that becomes a grid under the focus keeps it as its Tab stop.
function gridEntry(table, state) {
  const marked = table.querySelector('[data-kly-grid-cell]');
  if (marked && !marked.disabled) return;
  const focused = !marked && !state.last && table.contains(document.activeElement) ? gridCellOf(table, document.activeElement) : null;
  if (focused) {
    state.last = gridPosition(table, focused);
    state.inside = true;
    state.pointers = gridPointers;
  }
  const cell = (marked && gridCellOf(table, marked)) || gridCellAt(table, state.last || { row: 1, col: 0 });
  if (cell) gridMark(table, gridTarget(cell));
}

function gridPager(root, which) {
  const button = root.querySelector(`[data-slot=spreadsheet-pager-${which}]`);
  return button && !button.disabled ? button : null;
}

function gridPageStatus(root) {
  return root.querySelector('[data-slot=spreadsheet-pager-status]')?.textContent ?? '';
}

function gridEditorKey(table, state, cell, editor, event) {
  if (event.altKey || event.ctrlKey || event.metaKey) return;
  let row = 0, col = 0;
  switch (event.key) {
    // .NET commits on this keydown all the same. Without preventDefault, a commit rendered while the event is still dispatched (WebAssembly) moves
    // the focus to the value below, and the browser then activates it with this same Enter: its editor opened too.
    case 'Enter': event.preventDefault(); row = event.shiftKey ? -1 : 1; break;
    case 'Tab': event.preventDefault(); col = event.shiftKey ? -1 : 1; break;
    case 'Escape': break;
    default: return;
  }
  state.after = { editor, key: cell.parentElement.getAttribute('data-index'), position: gridPosition(table, cell), row, col };
}

function gridKey(root, table, state, event) {
  const target = event.target instanceof Element ? event.target : null;
  if (event.defaultPrevented || !target || !table.contains(target)) return;
  const cell = gridCellOf(table, target);
  if (!cell) return;
  if (gridComposing(event)) {
    // The input method's own key: Enter confirms the text and Escape cancels the conversion, in the editor as on a cell. The editor's
    // handler in .NET listens on the document: stopped here, it neither commits nor cancels. The default action is the input method's.
    if (target.matches(GRID_EDITOR) && GRID_EDITOR_KEYS.has(event.key)) event.stopPropagation();
    return;
  }
  if (target.matches(GRID_EDITOR)) return gridEditorKey(table, state, cell, target, event);

  const trigger = cell.querySelector(GRID_TRIGGER);
  const editable = trigger && !trigger.disabled ? trigger : null;
  const typed = gridTyped(event);
  if (typed !== null) {
    if (!editable) return;
    event.preventDefault();
    if (state.typing && state.typing.cell === cell) {
      state.typing.text = typed === '' ? (state.typing.text ?? '').slice(0, -1) : (state.typing.text ?? '') + typed;
      return;
    }
    state.typing = { cell, text: typed };
    editable.click();
    return;
  }
  if ((event.key === 'Enter' || event.key === 'F2') && editable && !event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey) {
    event.preventDefault();
    if (state.typing && state.typing.cell === cell) return;
    state.typing = { cell, text: null };
    editable.click();
    return;
  }

  if (event.altKey || event.metaKey || (event.ctrlKey && event.key !== 'Home' && event.key !== 'End')) return;
  const rows = gridRows(table);
  const here = gridPosition(table, cell);
  // From the last row of a page, PageDown shows the next page; from the first row, PageUp shows the previous one. The focus lands once it is rendered.
  const turn = event.key === 'PageDown' && here.row === rows.length && here.row > 1 ? gridPager(root, 'next')
    : event.key === 'PageUp' && here.row === 2 ? gridPager(root, 'prev')
    : null;
  if (turn) {
    event.preventDefault();
    state.typing = null;
    state.page = { status: gridPageStatus(root), position: { row: event.key === 'PageDown' ? 2 : Number.MAX_SAFE_INTEGER, col: here.col } };
    turn.click();
    return;
  }
  const height = cell.parentElement.getBoundingClientRect().height || 32;
  const page = Math.max(1, Math.floor((globalThis.innerHeight || 600) / height) - 1);
  const rtl = typeof getComputedStyle === 'function' && getComputedStyle(table).direction === 'rtl';
  const to = gridMove(event.key, here, { rows: rows.length, cols: cell.parentElement.cells.length, page }, { rtl, ctrlKey: event.ctrlKey });
  if (!to) return;
  event.preventDefault();
  state.typing = null;
  state.page = null;
  gridFocus(table, gridCellAt(table, to));
}

// After a render: the editor that opened gets the typed text, the focus follows a commit or a page turn, or comes back after a render took it.
function gridRendered(root, table, state, pointers) {
  const editor = table.querySelector(GRID_EDITOR);
  if (editor && state.typing && gridCellOf(table, editor) === state.typing.cell) {
    const text = state.typing.text;
    state.typing = null;
    if (text !== null) {
      editor.value = text;
      editor.dispatchEvent(new Event('input', { bubbles: true }));
    }
    editor.focus();
    editor.setSelectionRange?.(editor.value.length, editor.value.length);
  } else if (state.after && !state.after.editor.isConnected) {
    const after = state.after;
    state.after = null;
    const row = gridRows(table).find(r => r.getAttribute('data-index') === after.key);
    const position = row
      ? { row: gridRows(table).indexOf(row) + 1 + after.row, col: after.position.col + after.col }
      : { row: after.position.row, col: after.position.col + after.col };
    const cell = gridCellAt(table, { row: Math.max(2, position.row), col: position.col });
    if (cell) gridFocus(table, cell);
  } else if (state.page && gridPageStatus(root) !== state.page.status) {
    const cell = gridCellAt(table, state.page.position);
    state.page = null;
    if (cell) gridFocus(table, cell);
  } else if (!state.after && state.inside && state.last && state.pointers === pointers() && gridLost()) {
    const cell = gridCellAt(table, state.last);
    if (cell) gridFocus(table, cell);
  }
  gridEntry(table, state);
}

let gridPointers = 0;
let gridPointerWatch = false;
const GRID_ROOTS = new WeakSet();

/** Starts the grid keys on the root of a KlySpreadsheetImport. The root listens once, whatever review table it holds later. .NET makes the table a grid (data-kly-grid) once this returned. */
export function gridNavigation(root) {
  if (!root || GRID_ROOTS.has(root)) return;
  GRID_ROOTS.add(root);
  if (!gridPointerWatch && typeof document !== 'undefined') {
    gridPointerWatch = true;
    // A click anywhere tells a focus lost to a render (to restore) from a focus the user moved away (to leave alone).
    document.addEventListener('pointerdown', () => gridPointers++, true);
  }
  const pointers = () => gridPointers;
  const state = { last: null, inside: false, pointers: 0, typing: null, after: null, page: null };
  const table = () => root.querySelector('table[data-kly-grid]');
  const first = table();
  if (first) gridEntry(first, state);
  // Capture: the position is noted before Blazor's own handler runs the commit, which may render at once on WebAssembly.
  root.addEventListener('keydown', event => {
    const t = table();
    if (t) gridKey(root, t, state, event);
  }, true);
  root.addEventListener('focusin', event => {
    const t = table(), target = event.target instanceof Element ? event.target : null;
    const cell = t && target && t.contains(target) ? gridCellOf(t, target) : null;
    if (!cell) {
      state.inside = false;
      return;
    }
    state.inside = true;
    state.pointers = gridPointers;
    state.last = gridPosition(t, cell);
    if (state.typing && state.typing.cell !== cell) state.typing = null;
    if (!target.matches(GRID_EDITOR) && !target.hasAttribute('data-kly-grid-cell')) gridMark(t, target);
  });
  root.addEventListener('focusout', event => {
    const t = table(), next = event.relatedTarget instanceof Element ? event.relatedTarget : null;
    if (next && !(t && t.contains(next))) state.inside = false;
  });
  if (typeof MutationObserver !== 'undefined') {
    new MutationObserver(() => {
      const t = table();
      if (t) gridRendered(root, t, state, pointers);
    }).observe(root, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['disabled', 'data-kly-grid'] });
  }
}
