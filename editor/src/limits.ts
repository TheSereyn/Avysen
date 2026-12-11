// Keeps the document within what the host accepts. The host refuses a whole document that breaks a rule, so one
// bad value would stop the page saving. Markup, Markdown shortcuts and autolinks can all bring one in, so every
// change is put right here, in one place, whatever made it. The host still checks everything and repairs nothing.
import { Extension } from '@tiptap/core';
import type { Node, NodeType } from '@tiptap/pm/model';
import { Plugin, PluginKey, Selection, type EditorState, type Transaction } from '@tiptap/pm/state';

/** The schema's limits on values and nesting. The host's DocumentSchema has the same; editor/schema.json states both. */
export const limits = {
  /** How deeply nodes may nest, counting the document and its text. */
  maxDepth: 40,
  hrefMaxLength: 2048,
  titleMaxLength: 1000,
  languagePattern: '^[A-Za-z0-9_+#.\\-]{1,64}$',
  listTypes: ['1', 'a', 'A', 'i', 'I'],
  listStartMin: -2147483648,
  listStartMax: 2147483647,
  columnWidthMax: 100000,
};

const language = new RegExp(limits.languagePattern);

// The browser forgives more in an address than the host does, so the host part must be plain: a name of letters,
// digits, hyphens and underscores, or an IPv6 address. editor/fixtures/addresses.json holds both sides to this.
const plainAddress = /^https?:\/\/(?:[^\s/?#@\\]*@)?(?:\[[0-9a-f:.]+\]|[\p{L}\p{N}\p{M}\p{So}_-]+(?:\.[\p{L}\p{N}\p{M}\p{So}_-]+)*\.?)(?::\d*)?(?:[/?#]|$)/iu;

/** An address as a web link may hold it, or null if it can't be one the host accepts. */
export function webAddress(href: unknown): string | null {
  if (typeof href !== 'string' || !URL.canParse(href)) {
    return null;
  }

  return [href.trim(), new URL(href).href].find((address) => address.length <= limits.hrefMaxLength && plainAddress.test(address)) ?? null;
}

const isInteger = (value: unknown, min: number, max: number) => Number.isInteger(value) && (value as number) >= min && (value as number) <= max;

/** What each attribute that can arrive with a bad value must be; one that isn't goes back to its default. */
const rules: Record<string, (value: unknown) => boolean> = {
  start: (value) => isInteger(value, limits.listStartMin, limits.listStartMax),
  type: (value) => limits.listTypes.includes(value as string),
  language: (value) => typeof value === 'string' && language.test(value),
  colwidth: (value) => Array.isArray(value) && value.every((width) => isInteger(width, 0, limits.columnWidthMax)),
};

/** How many levels a node of a type needs, itself included: a quote needs three, for its paragraph and the text in it. */
function levelsOf(type: NodeType): number {
  if (type.isLeaf) {
    return 1;
  }

  return type.inlineContent ? 2 : 1 + levelsOf(type.contentMatch.defaultType!);
}

/** The blocks of text, images and embeds in a node, in order, without what they were nested in. */
function blocksOf(node: Node): Node[] {
  return node.isTextblock || node.isLeaf ? [node] : node.children.flatMap(blocksOf);
}

/** The change that brings a document within the limits, or null if it is already. */
export function withinLimits(state: EditorState): Transaction | null {
  const { tr } = state;
  fitChildren(tr, state.doc, 0, 1);
  // Autolink would otherwise look at the text again, and could put back a link just taken off.
  return tr.docChanged ? tr.setMeta('preventAutolink', true) : null;
}

/** Fits what a node holds, given where its content starts and its own level, counting the document as the first. */
function fitChildren(tr: Transaction, parent: Node, start: number, level: number) {
  parent.forEach((node, offset) => {
    const position = start + offset;
    if (!node.isInline && level + levelsOf(node.type) > limits.maxDepth) {
      flatten(tr, node, position);
      return;
    }

    fitAttributes(tr, node, position);
    fitLink(tr, node, position);
    fitChildren(tr, node, position + 1, level + 1);
  });
}

/** Puts a node's blocks where it is, one after another: their text is kept, and only the nesting goes. */
function flatten(tr: Transaction, node: Node, position: number) {
  const start = tr.mapping.map(position);
  const end = start + node.nodeSize;
  const holdsCursor = tr.selection.from >= start && tr.selection.to <= end;
  const blocks = blocksOf(node);
  tr.replaceWith(start, end, blocks);
  if (holdsCursor) {
    tr.setSelection(Selection.near(tr.doc.resolve(start + blocks.reduce((size, block) => size + block.nodeSize, 0)), -1));
  }
}

function fitAttributes(tr: Transaction, node: Node, position: number) {
  for (const [name, value] of Object.entries(node.attrs)) {
    const rule = rules[name];
    const fallback = node.type.spec.attrs?.[name]?.default;
    if (rule && value !== fallback && !rule(value)) {
      tr.setNodeAttribute(tr.mapping.map(position), name, fallback);
    }
  }
}

/** A link whose address can't be kept becomes plain text; a title that's too long goes. */
function fitLink(tr: Transaction, node: Node, position: number) {
  const link = node.marks.find((mark) => mark.type.name === 'link');
  if (!link) {
    return;
  }

  const href = webAddress(link.attrs['href']);
  const title = String(link.attrs['title'] ?? '').length > limits.titleMaxLength ? null : link.attrs['title'];
  if (href === link.attrs['href'] && title === link.attrs['title']) {
    return;
  }

  const start = tr.mapping.map(position);
  tr.removeMark(start, start + node.nodeSize, link);
  if (href !== null) {
    tr.addMark(start, start + node.nodeSize, link.type.create({ ...link.attrs, href, title }));
  }
}

/** Brings the document within the limits after every change; undoing the change undoes both. */
export const Limits = Extension.create({
  name: 'limits',

  addProseMirrorPlugins() {
    return [
      new Plugin({
        key: new PluginKey('limits'),
        appendTransaction: (transactions, _before, state) => (transactions.some((transaction) => transaction.docChanged) ? withinLimits(state) : null),
      }),
    ];
  },
});
