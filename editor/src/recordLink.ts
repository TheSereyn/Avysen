// A link to a page or an Area. The document holds only what it links to; the title shown is the target's
// current one, which .NET supplies, so renaming the target carries through to every link to it.
import { mergeAttributes, Node } from '@tiptap/core';
import type { Node as ProseMirrorNode } from '@tiptap/pm/model';
import { NodeSelection } from '@tiptap/pm/state';

export type LinkKind = 'page' | 'area';

export type LinkState = 'live' | 'archived' | 'deleted' | 'missing';

/** A page or Area as .NET describes it to the editor. */
export interface LinkTarget {
  kind: LinkKind;
  id: string;
  title: string;
  state: LinkState;
}

export interface RecordLinkOptions {
  /** The targets of the links in the document as it opens. */
  targets: LinkTarget[];
  /** Asks .NET about a target the editor hasn't been told of, such as one pasted from another page. */
  describe: ((kind: LinkKind, id: string) => Promise<LinkTarget | null>) | null;
}

export interface RecordLinkStorage {
  targets: Map<string, LinkTarget>;
}

declare module '@tiptap/core' {
  interface Storage {
    recordLink: RecordLinkStorage;
  }
}

export const recordId = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;

const key = (kind: string, id: string) => `${kind}:${id}`;

/** Where the app shows a target. */
export const hrefOf = (kind: string, id: string) => `${kind === 'area' ? 'areas' : 'pages'}/${id}`;

/** The text a link shows: its target's title, with what has become of it. */
export function textOf(kind: string, target: LinkTarget | undefined): string {
  const noun = kind === 'area' ? 'area' : 'page';
  if (target === undefined) {
    return `Linked ${noun}`;
  }

  switch (target.state) {
    case 'missing':
      return `Missing ${noun}`;
    case 'archived':
      return `${target.title} (archived)`;
    case 'deleted':
      return `${target.title} (deleted)`;
    default:
      return target.title;
  }
}

export const RecordLink = Node.create<RecordLinkOptions, RecordLinkStorage>({
  name: 'recordLink',
  group: 'inline',
  inline: true,
  atom: true,
  selectable: true,

  addOptions() {
    return { targets: [], describe: null };
  },

  addStorage() {
    return { targets: new Map(this.options.targets.map((target) => [key(target.kind, target.id), target])) };
  },

  addAttributes() {
    return {
      kind: { default: null, parseHTML: (element) => element.getAttribute('data-kind') },
      id: { default: null, parseHTML: (element) => element.getAttribute('data-id') },
    };
  },

  parseHTML() {
    return [{
      tag: 'a[data-record-link]',
      getAttrs: (element) => {
        const kind = element.getAttribute('data-kind');
        const id = element.getAttribute('data-id');
        return (kind === 'page' || kind === 'area') && id !== null && recordId.test(id) ? null : false;
      },
    }];
  },

  renderHTML({ node, HTMLAttributes }) {
    const { kind, id } = node.attrs as { kind: string; id: string };
    return ['a', mergeAttributes(HTMLAttributes, { 'data-record-link': '', 'data-kind': kind, 'data-id': id, href: hrefOf(kind, id) }),
      textOf(kind, this.storage.targets.get(key(kind, id)))];
  },

  renderText({ node }) {
    const { kind, id } = node.attrs as { kind: string; id: string };
    return textOf(kind, this.storage.targets.get(key(kind, id)));
  },

  addNodeView() {
    const storage = this.storage;
    const describe = this.options.describe;
    return ({ node }) => {
      const dom = document.createElement('a');
      dom.className = 'record-link';
      dom.contentEditable = 'false';
      let current: ProseMirrorNode = node;

      const render = () => {
        const { kind, id } = current.attrs as { kind: string; id: string };
        const target = storage.targets.get(key(kind, id));
        dom.href = hrefOf(kind, id);
        dom.dataset['state'] = target?.state ?? 'unknown';
        dom.textContent = textOf(kind, target);
      };

      render();
      const { kind, id } = current.attrs as { kind: LinkKind; id: string };
      if (!storage.targets.has(key(kind, id)) && describe) {
        void describe(kind, id).then((target) => {
          if (target) {
            storage.targets.set(key(target.kind, target.id), target);
            render();
          }
        });
      }

      return {
        dom,
        update: (updated) => {
          if (updated.type !== current.type) {
            return false;
          }

          current = updated;
          render();
          return true;
        },
        ignoreMutation: () => true,
      };
    };
  },

  addKeyboardShortcuts() {
    return {
      // A selected link opens with Enter, as it would by a click.
      Enter: ({ editor }) => {
        const { selection } = editor.state;
        if (!(selection instanceof NodeSelection) || selection.node.type.name !== this.name) {
          return false;
        }

        const dom = editor.view.nodeDOM(selection.from);
        if (dom instanceof HTMLAnchorElement) {
          dom.click();
        }

        return true;
      },
    };
  },
});
