// The slash menu: typing / at the start of a line or after a space lists the blocks that can be
// inserted there, filtered by what is typed after it. It works by keyboard alone.
import { Extension, type Editor, type Range } from '@tiptap/core';
import { PluginKey } from '@tiptap/pm/state';
import Suggestion from '@tiptap/suggestion';
import { menuRenderer } from './menu.ts';

/** A block the menu can insert. */
export interface SlashItem {
  id: string;
  title: string;
  /** Other words that find it, such as h1 or todo. */
  keywords: string[];
  run(editor: Editor, range: Range): void;
}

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
  { id: 'horizontalRule', title: 'Divider', keywords: ['hr', 'rule', 'line', 'separator'], run: block((editor) => editor.chain().focus().setHorizontalRule().run()) },
];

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
        items: ({ query }) => filterSlashItems(query),
        command: ({ editor, range, props }) => props.run(editor, range),
        render: menuRenderer<SlashItem>({ label: 'Insert a block', empty: 'No blocks match' }),
      }),
    ];
  },
});
