// Simple tables: rows and columns of cells, an optional header row, and nothing merged. The table extension's
// own node view sizes columns through the CSSOM, which the Content Security Policy allows; nothing here writes a
// style attribute.
import { Extension } from '@tiptap/core';
import { Table, TableCell, TableHeader, TableRow } from '@tiptap/extension-table';

/** A cell never spans more than one row or column, whatever pasted markup says; the table is made whole around it. */
function cellAttributes(parent: Record<string, unknown> | undefined) {
  const align = parent?.['align'] as Record<string, unknown> | undefined;
  return {
    ...parent,
    colspan: { default: 1, parseHTML: () => 1 },
    rowspan: { default: 1, parseHTML: () => 1 },
    // Drawn with a data attribute and the app's CSS: a style attribute would be refused by the policy.
    align: {
      ...align,
      renderHTML: (attributes: Record<string, unknown>) => {
        const value = attributes['align'];
        return value === 'left' || value === 'center' || value === 'right' ? { 'data-align': value } : {};
      },
    },
  };
}

export const SimpleTableCell = TableCell.extend({
  addAttributes() {
    return cellAttributes(this.parent?.() as Record<string, unknown> | undefined);
  },
});

export const SimpleTableHeader = TableHeader.extend({
  addAttributes() {
    return cellAttributes(this.parent?.() as Record<string, unknown> | undefined);
  },
});

/** Without resizing, so columns are never sized by style attributes, which the Content Security Policy blocks. */
export const SimpleTable = Table.configure({ resizable: false });

export { TableRow };

/** The keys that change a table, with the cursor in it. Each does nothing outside a table. */
export const tableKeys = {
  'Alt-Shift-ArrowDown': 'addRowAfter',
  'Alt-Shift-ArrowUp': 'addRowBefore',
  'Alt-Shift-ArrowRight': 'addColumnAfter',
  'Alt-Shift-ArrowLeft': 'addColumnBefore',
  'Alt-Shift-Backspace': 'deleteRow',
  'Alt-Shift-Delete': 'deleteColumn',
} as const;

export const TableKeys = Extension.create({
  name: 'tableKeys',

  addKeyboardShortcuts() {
    return Object.fromEntries(Object.entries(tableKeys).map(([key, command]) =>
      [key, () => this.editor.isActive('table') && this.editor.commands[command]()]));
  },
});
