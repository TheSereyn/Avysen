// The slash menu: typing / at the start of a line or after a space lists the blocks that can be
// inserted there, filtered by what is typed after it. It works by keyboard alone.
import { Extension, type Editor, type Range } from '@tiptap/core';
import { PluginKey } from '@tiptap/pm/state';
import Suggestion, { type SuggestionProps } from '@tiptap/suggestion';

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

let menus = 0;

/** The menu's element and keys, while it is open. */
class SlashMenuView {
  private readonly element: HTMLElement;
  private readonly unmount: () => void;
  private readonly id = `slash-menu-${++menus}`;
  private props: SuggestionProps<SlashItem, SlashItem>;
  private active = 0;

  constructor(props: SuggestionProps<SlashItem, SlashItem>) {
    this.props = props;
    this.element = document.createElement('div');
    this.element.className = 'slash-menu';
    this.element.id = this.id;
    this.element.setAttribute('role', 'listbox');
    this.element.setAttribute('aria-label', 'Insert a block');
    // Pressing in the menu mustn't take focus from the text.
    this.element.addEventListener('mousedown', (event) => event.preventDefault());
    this.render();
    this.unmount = props.mount(this.element);
  }

  update(props: SuggestionProps<SlashItem, SlashItem>) {
    this.props = props;
    this.active = 0;
    this.render();
  }

  onKeyDown(event: KeyboardEvent): boolean {
    const count = this.props.items.length;
    switch (event.key) {
      case 'ArrowDown':
        this.move(count === 0 ? 0 : (this.active + 1) % count);
        return true;
      case 'ArrowUp':
        this.move(count === 0 ? 0 : (this.active - 1 + count) % count);
        return true;
      case 'Enter':
      case 'Tab':
        const item = this.props.items[this.active];
        if (!item) {
          return false;
        }

        this.props.command(item);
        return true;
      default:
        return false;
    }
  }

  destroy() {
    const dom = this.props.editor.view.dom;
    dom.removeAttribute('aria-activedescendant');
    dom.removeAttribute('aria-controls');
    this.unmount();
  }

  private move(index: number) {
    this.active = index;
    this.render();
  }

  private render() {
    const items = this.props.items;
    const options = items.map((item, index) => {
      const option = document.createElement('div');
      option.id = `${this.id}-${item.id}`;
      option.className = 'slash-item';
      option.setAttribute('role', 'option');
      option.setAttribute('aria-selected', String(index === this.active));
      option.textContent = item.title;
      option.addEventListener('click', () => this.props.command(item));
      return option;
    });

    if (options.length === 0) {
      const empty = document.createElement('div');
      empty.className = 'slash-empty';
      empty.setAttribute('role', 'option');
      empty.setAttribute('aria-disabled', 'true');
      empty.textContent = 'No blocks match';
      options.push(empty);
    }

    this.element.replaceChildren(...options);
    // The text keeps focus, so the editor names the option a screen reader should announce.
    const dom = this.props.editor.view.dom;
    dom.setAttribute('aria-controls', this.id);
    const active = items.length > 0 ? options[this.active] : undefined;
    if (active) {
      dom.setAttribute('aria-activedescendant', active.id);
      active.scrollIntoView?.({ block: 'nearest' });
    } else {
      dom.removeAttribute('aria-activedescendant');
    }
  }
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
        render: () => {
          let view: SlashMenuView | null = null;
          return {
            onStart: (props) => {
              view = new SlashMenuView(props);
            },
            onUpdate: (props) => view?.update(props),
            onKeyDown: ({ event }) => view?.onKeyDown(event) ?? false,
            onExit: () => {
              view?.destroy();
              view = null;
            },
          };
        },
      }),
    ];
  },
});
