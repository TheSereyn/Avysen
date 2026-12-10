// The list a suggestion opens beside the text, such as the slash menu or the link picker. The text keeps
// focus throughout: arrow keys choose, Enter or Tab takes the chosen item, and Escape closes the list.
import type { SuggestionProps } from '@tiptap/suggestion';

export interface MenuItem {
  title: string;
  /** Shown beside the title in the supporting style, such as what kind of thing it is. */
  detail?: string;
}

export interface MenuText {
  /** The list's accessible name. */
  label: string;
  /** What the list says when nothing matches. */
  empty: string;
}

let menus = 0;

/** The list's element and keys, while it is open. */
export class MenuView<T extends MenuItem> {
  private readonly element: HTMLElement;
  private readonly unmount: () => void;
  private readonly id = `editor-menu-${++menus}`;
  private props: SuggestionProps<T, T>;
  private readonly text: MenuText;
  private active = 0;

  constructor(props: SuggestionProps<T, T>, text: MenuText) {
    this.props = props;
    this.text = text;
    this.element = document.createElement('div');
    this.element.className = 'editor-menu';
    this.element.id = this.id;
    this.element.setAttribute('role', 'listbox');
    this.element.setAttribute('aria-label', text.label);
    // Pressing in the menu mustn't take focus from the text.
    this.element.addEventListener('mousedown', (event) => event.preventDefault());
    this.render();
    this.unmount = props.mount(this.element);
  }

  update(props: SuggestionProps<T, T>) {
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
      case 'Tab': {
        const item = this.props.items[this.active];
        if (!item) {
          return false;
        }

        this.props.command(item);
        return true;
      }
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
      option.id = `${this.id}-${index}`;
      option.className = 'editor-menu-item';
      option.setAttribute('role', 'option');
      option.setAttribute('aria-selected', String(index === this.active));
      option.append(item.title);
      if (item.detail) {
        const detail = document.createElement('span');
        detail.className = 'editor-menu-detail';
        detail.textContent = item.detail;
        option.append(' ', detail);
      }

      option.addEventListener('click', () => this.props.command(item));
      return option;
    });

    if (options.length === 0) {
      const empty = document.createElement('div');
      empty.className = 'editor-menu-empty';
      empty.setAttribute('role', 'option');
      empty.setAttribute('aria-disabled', 'true');
      empty.textContent = this.text.empty;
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

/** The renderer a suggestion plugin takes, showing a menu with these words. */
export function menuRenderer<T extends MenuItem>(text: MenuText) {
  return () => {
    let view: MenuView<T> | null = null;
    return {
      onStart: (props: SuggestionProps<T, T>) => {
        view = new MenuView(props, text);
      },
      onUpdate: (props: SuggestionProps<T, T>) => view?.update(props),
      onKeyDown: ({ event }: { event: KeyboardEvent }) => view?.onKeyDown(event) ?? false,
      onExit: () => {
        view?.destroy();
        view = null;
      },
    };
  };
}
