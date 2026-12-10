// The link picker: typing [[ or @ lists the pages and Areas whose titles hold what is typed after it, and
// inserts a link to the one chosen. .NET finds them; the island only shows the list. Tasks aren't offered:
// a page shows a task by embedding it.
import { Extension } from '@tiptap/core';
import { PluginKey } from '@tiptap/pm/state';
import Suggestion from '@tiptap/suggestion';
import { menuRenderer, type MenuItem } from './menu.ts';
import type { LinkTarget } from './recordLink.ts';

/** A target as the picker lists it. */
export interface LinkPickerItem extends MenuItem {
  target: LinkTarget;
}

export interface LinkPickerOptions {
  /** Finds the targets whose titles hold the text; null where the page can't link, as in a test. */
  search: ((query: string) => Promise<LinkTarget[]>) | null;
  /** The element the list is placed in, so the page's styles reach it. */
  container: HTMLElement | null;
}

/** The picker's items for what .NET found. */
export const pickerItems = (targets: LinkTarget[]): LinkPickerItem[] =>
  targets.map((target) => ({ title: target.title, detail: target.kind === 'area' ? 'Area' : 'Page', target }));

export const LinkPicker = Extension.create<LinkPickerOptions>({
  name: 'linkPicker',

  addOptions() {
    return { search: null, container: null };
  },

  addProseMirrorPlugins() {
    const search = this.options.search;
    if (!search) {
      return [];
    }

    const editor = this.editor;
    const picker = (char: string, allowSpaces: boolean) => Suggestion<LinkPickerItem, LinkPickerItem>({
      editor,
      pluginKey: new PluginKey(`linkPicker${char}`),
      char,
      // After [[ a title can be typed whole; after @, a word, as in a mention.
      allowSpaces,
      ...(this.options.container ? { container: this.options.container } : {}),
      items: async ({ query }) => pickerItems(await search(query)),
      command: ({ editor: current, range, props }) => {
        const { kind, id } = props.target;
        current.storage.recordLink.targets.set(`${kind}:${id}`, props.target);
        current.chain().focus().insertContentAt(range, [{ type: 'recordLink', attrs: { kind, id } }, { type: 'text', text: ' ' }]).run();
      },
      render: menuRenderer<LinkPickerItem>({ label: 'Link to a page or area', empty: 'No pages or areas match' }),
    });

    return [picker('[[', true), picker('@', false)];
  },
});
