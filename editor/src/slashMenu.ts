// The slash menu: typing / at the start of a line or after a space lists the blocks that can be
// inserted there, filtered by what is typed after it. It works by keyboard alone.
import { Extension, type Editor, type Range } from '@tiptap/core';
import { PluginKey } from '@tiptap/pm/state';
import Suggestion from '@tiptap/suggestion';
import { canAddFiles, chooseFiles } from './attachments.ts';
import { menuRenderer } from './menu.ts';
import { tableKeys } from './tables.ts';

/** A block the menu can insert. */
export interface SlashItem {
  id: string;
  title: string;
  /** Shown beside the title, such as the keys that do the same. */
  detail?: string;
  /** Other words that find it, such as h1 or todo. */
  keywords: string[];
  run(editor: Editor, range: Range): void;
  /** Whether the editor can offer it here; always, if not given. */
  available?(editor: Editor): boolean;
}

/** An extension's options, by its name. */
const optionsOf = (editor: Editor, name: string) =>
  editor.extensionManager.extensions.find((extension) => extension.name === name)?.options as Record<string, unknown> | undefined;

const block = (run: (editor: Editor) => unknown) => (editor: Editor, range: Range) => {
  editor.chain().focus().deleteRange(range).run();
  run(editor);
};

/** Every block the menu offers, in the order it lists them. */
export const slashItems: SlashItem[] = [
  { id: 'paragraph', title: 'Text', keywords: ['paragraph', 'plain'], run: block((editor) => editor.chain().focus().setParagraph().run()) },
  { id: 'heading1', title: 'Heading 1', keywords: ['h1', 'title'], run: block((editor) => editor.chain().focus().setHeading({ level: 1 }).run()) },
  { id: 'heading2', title: 'Heading 2', keywords: ['h2', 'subtitle'], run: block((editor) => editor.chain().focus().setHeading({ level: 2 }).run()) },
  { id: 'heading3', title: 'Heading 3', keywords: ['h3'], run: block((editor) => editor.chain().focus().setHeading({ level: 3 }).run()) },
  { id: 'bulletList', title: 'Bulleted list', keywords: ['ul', 'bullets', 'unordered'], run: block((editor) => editor.chain().focus().toggleBulletList().run()) },
  { id: 'orderedList', title: 'Numbered list', keywords: ['ol', 'ordered', 'numbers'], run: block((editor) => editor.chain().focus().toggleOrderedList().run()) },
  { id: 'taskList', title: 'Checklist', keywords: ['todo', 'checkbox', 'tick'], run: block((editor) => editor.chain().focus().toggleTaskList().run()) },
  { id: 'blockquote', title: 'Quote', keywords: ['blockquote', 'citation'], run: block((editor) => editor.chain().focus().toggleBlockquote().run()) },
  { id: 'codeBlock', title: 'Code block', keywords: ['code', 'pre', 'snippet'], run: block((editor) => editor.chain().focus().toggleCodeBlock().run()) },
  { id: 'callout', title: 'Callout', keywords: ['note', 'info', 'aside', 'warning'], run: block((editor) => editor.chain().focus().toggleCallout().run()) },
  {
    id: 'taskRef',
    title: 'Create task here',
    keywords: ['task', 'new task', 'embed'],
    available: (editor) => typeof optionsOf(editor, 'taskRef')?.['createTask'] === 'function',
    // The task is made in the page's Area once its title is given, then shown where the menu was.
    run: (editor, range) => {
      editor.chain().focus().deleteRange(range).run();
      const createTask = optionsOf(editor, 'taskRef')?.['createTask'] as (() => Promise<string | null>) | undefined;
      void createTask?.().then((taskId) => {
        const chain = editor.chain().focus();
        if (taskId) {
          chain.insertContent({ type: 'taskRef', attrs: { taskId } });
        }

        chain.run();
      });
    },
  },
  {
    id: 'taskQuery',
    title: 'Task list',
    keywords: ['tasks', 'embed', 'filter'],
    available: (editor) => typeof optionsOf(editor, 'taskQuery')?.['component'] === 'string',
    run: block((editor) => editor.chain().focus().insertContent({ type: 'taskQuery' }).run()),
  },
  {
    id: 'file',
    title: 'Image or file',
    keywords: ['picture', 'photo', 'attachment', 'upload', 'pdf'],
    available: canAddFiles,
    // The system's file chooser; through the file chooser portal in the Flatpak.
    run: block(chooseFiles),
  },
  {
    id: 'table',
    title: 'Table',
    keywords: ['grid', 'columns', 'rows'],
    // Three by three with a header row; not inside another table.
    available: (editor) => !editor.isActive('table'),
    run: block((editor) => editor.chain().focus().insertTable({ rows: 3, cols: 3, withHeaderRow: true }).run()),
  },
  { id: 'horizontalRule', title: 'Divider', keywords: ['hr', 'rule', 'line', 'separator'], run: block((editor) => editor.chain().focus().setHorizontalRule().run()) },
];

/** What the menu offers inside a table, to change it. Each works on the row or column the cursor is in. */
const keyNames: Record<string, string> = { ArrowDown: '↓', ArrowUp: '↑', ArrowRight: '→', ArrowLeft: '←' };

/** The keys that run a table command, as the menu shows them, such as Alt+Shift+↓. */
function keysFor(command: string): { detail?: string } {
  const key = Object.entries(tableKeys).find(([, name]) => name === command)?.[0];
  return key ? { detail: key.split('-').map((part) => keyNames[part] ?? part).join('+') } : {};
}

export const tableItems: SlashItem[] = (
  [
    ['addRowAfter', 'Add row below', ['row', 'insert']],
    ['addRowBefore', 'Add row above', ['row', 'insert']],
    ['addColumnAfter', 'Add column right', ['column', 'insert']],
    ['addColumnBefore', 'Add column left', ['column', 'insert']],
    ['deleteRow', 'Delete row', ['row', 'remove']],
    ['deleteColumn', 'Delete column', ['column', 'remove']],
    ['toggleHeaderRow', 'Header row', ['heading row', 'title row', 'row']],
    ['deleteTable', 'Delete table', ['remove table']],
  ] as const
).map(([command, title, keywords]) => ({
  id: command,
  title,
  ...keysFor(command),
  keywords: [...keywords],
  available: (editor: Editor) => editor.isActive('table'),
  run: block((editor) => editor.chain().focus()[command]().run()),
}));

// First, so that in a table the menu opens on what changes it.
slashItems.unshift(...tableItems);

/** The items whose title or keywords start with what was typed, ignoring case; every item for nothing typed. */
export function filterSlashItems(query: string, items: SlashItem[] = slashItems): SlashItem[] {
  const typed = query.trim().toLowerCase();
  if (typed === '') {
    return items;
  }

  return items.filter((item) =>
    [item.title, ...item.title.split(' '), ...item.keywords].some((word) => word.toLowerCase().startsWith(typed)));
}

export interface SlashMenuOptions {
  /** The element the menu is placed in, so the page's styles reach it. */
  container: HTMLElement | null;
}

export const SlashMenu = Extension.create<SlashMenuOptions>({
  name: 'slashMenu',

  addOptions() {
    return { container: null };
  },

  addProseMirrorPlugins() {
    return [
      Suggestion<SlashItem, SlashItem>({
        editor: this.editor,
        pluginKey: new PluginKey('slashMenu'),
        char: '/',
        ...(this.options.container ? { container: this.options.container } : {}),
        items: ({ query, editor }) => filterSlashItems(query).filter((item) => item.available?.(editor) ?? true),
        command: ({ editor, range, props }) => props.run(editor, range),
        render: menuRenderer<SlashItem>({ label: 'Insert a block', empty: 'No blocks match' }),
      }),
    ];
  },
});
