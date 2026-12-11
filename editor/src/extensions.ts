import { InputRule, mergeAttributes, type AnyExtension } from '@tiptap/core';
import Blockquote from '@tiptap/extension-blockquote';
import Bold from '@tiptap/extension-bold';
import Code from '@tiptap/extension-code';
import CodeBlock from '@tiptap/extension-code-block';
import Document from '@tiptap/extension-document';
import HardBreak from '@tiptap/extension-hard-break';
import Heading from '@tiptap/extension-heading';
import HorizontalRule from '@tiptap/extension-horizontal-rule';
import Italic from '@tiptap/extension-italic';
import Link from '@tiptap/extension-link';
import { BulletList, ListItem, ListKeymap, OrderedList, TaskItem, TaskList } from '@tiptap/extension-list';
import Paragraph from '@tiptap/extension-paragraph';
import Strike from '@tiptap/extension-strike';
import Text from '@tiptap/extension-text';
import { Dropcursor, Gapcursor, TrailingNode, UndoRedo } from '@tiptap/extensions';
import { Attachment, Attachments, Image, type StoredAttachment } from './attachments.ts';
import { Callout } from './callout.ts';
import { TaskQuery, TaskRef, type EmbedComponents, type EmbedContext } from './embeds.ts';
import { Limits, webAddress } from './limits.ts';
import { LinkPicker } from './linkPicker.ts';
import { PasteCleanup } from './paste.ts';
import { RecordLink, type LinkKind, type LinkTarget } from './recordLink.ts';
import { SlashMenu } from './slashMenu.ts';
import { SimpleTable, SimpleTableCell, SimpleTableHeader, TableKeys, TableRow } from './tables.ts';

/** What the page tells the editor when it creates it. */
export interface ExtensionOptions {
  /** The Blazor root component registered for each kind of embed. */
  embeds: EmbedComponents;
  /** The element the editor is in, which holds its menus. */
  container?: HTMLElement | null;
  /** What embeds are told about the page. */
  embedContext?: EmbedContext;
  /** Creates a task in the page's Area and gives its ID, for "Create task here"; without it, the slash menu doesn't offer it. */
  createTask?: (() => Promise<string | null>) | null;
  /** The targets of the links in the document as it opens. */
  linkTargets?: LinkTarget[];
  /** Finds pages and Areas to link to; without it, the link picker is off. */
  findLinkTargets?: ((query: string) => Promise<LinkTarget[]>) | null;
  /** Describes a link target the editor wasn't told of. */
  describeLinkTarget?: ((kind: LinkKind, id: string) => Promise<LinkTarget | null>) | null;
  /** Stores a pasted, dropped or chosen file; without it, files can't be added. */
  uploadFile?: ((file: File) => Promise<StoredAttachment | null>) | null;
  /** Says a file is too large to add, without sending it. */
  refuseFile?: ((file: File) => void) | null;
  /** The largest file that may be added, in bytes. */
  maxFileSize?: number;
}

/** The extensions every Avysen editor uses. Their node and mark types are the document schema. */
export function extensions(options: ExtensionOptions = { embeds: {} }): AnyExtension[] {
  return [
    Document,
    Paragraph,
    Text,
    HardBreak,
    RecordLink.configure({ targets: options.linkTargets ?? [], describe: options.describeLinkTarget ?? null }),
    // The page's title is its only h1, so a document's headings are drawn a level down: heading 1 is an h2.
    // Copied headings read back at the level they were drawn from; pasted ones fit into the three levels.
    Heading.extend({
      parseHTML() {
        return [1, 2, 3, 4, 5, 6].map((tag) => ({ tag: `h${tag}`, attrs: { level: Math.min(Math.max(tag - 1, 1), 3) } }));
      },
      renderHTML({ node, HTMLAttributes }) {
        return [`h${Number(node.attrs['level']) + 1}`, mergeAttributes(this.options.HTMLAttributes, HTMLAttributes), 0];
      },
    }).configure({ levels: [1, 2, 3] }),
    Bold,
    Italic,
    Strike,
    Code,
    // Links open from the app's own handler, never by a click inside the editor, and only to the web. A link
    // keeps only its address and title: the target and rel it renders with come from the options, never from
    // pasted markup, so the host can refuse anything else.
    Link.extend({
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
    }).configure({ openOnClick: false, autolink: true, protocols: [], isAllowedUri: (url) => webAddress(url) !== null }),
    Blockquote,
    CodeBlock,
    HorizontalRule,
    Callout,
    BulletList,
    OrderedList,
    ListItem,
    TaskList,
    // A checklist item is page content, not a task, and its box is named by its text.
    TaskItem.configure({ nested: true, a11y: { checkboxLabel: (node) => `Checklist item: ${node.textContent || 'empty'}` } }),
    ListKeymap,
    SimpleTable,
    TableRow,
    SimpleTableHeader,
    SimpleTableCell,
    TableKeys,
    Image,
    Attachment,
    PasteCleanup,
    Limits,
    Attachments.configure({ upload: options.uploadFile ?? null, refuse: options.refuseFile ?? null, maxSize: options.maxFileSize ?? 0 }),
    TaskRef.configure({ component: options.embeds.taskRef ?? null, createTask: options.createTask ?? null }),
    TaskQuery.configure({ component: options.embeds.taskQuery ?? null, context: () => options.embedContext ?? {} }),
    UndoRedo,
    Dropcursor,
    Gapcursor,
    TrailingNode,
    SlashMenu.configure({ container: options.container ?? null }),
    LinkPicker.configure({ search: options.findLinkTargets ?? null, container: options.container ?? null }),
  ];
}
