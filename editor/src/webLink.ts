// Links to the web. In a document being edited, a click puts the cursor in a link's text, so opening one takes
// Ctrl+click, or Alt+Enter with the cursor in it. Either asks the browser for a new window, which the shell refuses
// and hands to the system's browser instead.
import { InputRule, mergeAttributes } from '@tiptap/core';
import Link from '@tiptap/extension-link';
import type { Mark, ResolvedPos } from '@tiptap/pm/model';
import { Plugin, PluginKey } from '@tiptap/pm/state';
import { webAddress } from './limits.ts';

const linkIn = (marks: readonly Mark[] | undefined) => marks?.find((mark) => mark.type.name === 'link');

/** The web link a position is in or at either end of, or undefined. */
export const linkAt = (position: ResolvedPos) => linkIn(position.nodeAfter?.marks) ?? linkIn(position.nodeBefore?.marks);

/** What hovering a link says: its own title, if it has one, where it goes and how to open it. */
export const hintOf = (link: Mark) =>
  [link.attrs['title'], link.attrs['href'], 'Ctrl+click or Alt+Enter to open'].filter(Boolean).join('\n');

/** Opens a link's address outside the app, if it is one a page may link to. */
function open(link: Mark | undefined): boolean {
  const address = webAddress(link?.attrs['href']);
  if (address === null) {
    return false;
  }

  window.open(address, '_blank', 'noopener,noreferrer');
  return true;
}

// A link keeps only its address and title: the target and rel it renders with come from the options, never from
// pasted markup, so the host can refuse anything else.
export const WebLink = Link.extend({
  addAttributes() {
    return { href: { default: null, parseHTML: (element) => element.getAttribute('href') }, title: { default: null } };
  },

  // [text](https://address) becomes a link, as in Markdown.
  addInputRules() {
    return [
      new InputRule({
        find: /\[([^\]]+)\]\((https?:\/\/[^\s)]+)\)$/i,
        handler: ({ state, range, match }) => {
          const [, text, href] = match;
          if (!text || !href) {
            return null;
          }

          state.tr.replaceWith(range.from, range.to, state.schema.text(text, [this.type.create({ href })])).removeStoredMark(this.type);
        },
      }),
    ];
  },

  // Only what the editor shows has the hint: what is copied keeps the link's own title.
  addMarkView() {
    const shared = this.options.HTMLAttributes;
    return ({ mark, HTMLAttributes }) => {
      const dom = document.createElement('a');
      Object.entries(mergeAttributes(shared, HTMLAttributes)).forEach(([name, value]) => value != null && dom.setAttribute(name, String(value)));
      dom.title = hintOf(mark);
      return { dom, contentDOM: dom };
    };
  },

  addKeyboardShortcuts() {
    return { 'Alt-Enter': ({ editor }) => open(linkAt(editor.state.selection.$from)) };
  },

  addProseMirrorPlugins() {
    return [
      ...(this.parent?.() ?? []),
      new Plugin({
        key: new PluginKey('openWebLink'),
        props: {
          handleClick(view, position, event) {
            const onLink = event.target instanceof Element && event.target.closest('a[href]') !== null;
            return onLink && event.ctrlKey && event.button === 0 && open(linkAt(view.state.doc.resolve(position)));
          },
        },
      }),
    ];
  },
}).configure({ openOnClick: false, autolink: true, protocols: [], isAllowedUri: (url) => webAddress(url) !== null });
