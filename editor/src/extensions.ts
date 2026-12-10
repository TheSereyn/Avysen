import type { AnyExtension } from '@tiptap/core';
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
import { Table, TableCell, TableHeader, TableRow } from '@tiptap/extension-table';
import Text from '@tiptap/extension-text';
import { Dropcursor, Gapcursor, TrailingNode, UndoRedo } from '@tiptap/extensions';
import { TaskRef, type EmbedComponents } from './embeds.ts';

/** What the page tells the editor when it creates it. */
export interface ExtensionOptions {
  /** The Blazor root component registered for each kind of embed. */
  embeds: EmbedComponents;
}

/** The extensions every Avysen editor uses. Their node and mark types are the document schema. */
export function extensions(options: ExtensionOptions = { embeds: {} }): AnyExtension[] {
  return [
    Document,
    Paragraph,
    Text,
    HardBreak,
    Heading.configure({ levels: [1, 2, 3] }),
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
    }).configure({ openOnClick: false, autolink: true, protocols: [], isAllowedUri: (url) => /^https?:\/\//i.test(url) }),
    Blockquote,
    CodeBlock,
    HorizontalRule,
    BulletList,
    OrderedList,
    ListItem,
    TaskList,
    TaskItem.configure({ nested: true }),
    ListKeymap,
    // Without resizing, so columns are never sized by style attributes, which the Content Security Policy blocks.
    Table.configure({ resizable: false }),
    TableRow,
    TableHeader,
    TableCell,
    TaskRef.configure({ component: options.embeds.taskRef ?? null }),
    UndoRedo,
    Dropcursor,
    Gapcursor,
    TrailingNode,
  ];
}
