// The editor island's entry point, loaded by Blazor as a JavaScript module. It holds no application
// logic: .NET owns every state change, and the island only edits text and reports it (decision 0003).
import { Editor, type JSONContent } from '@tiptap/core';
import { extensions } from './extensions.ts';
import type { EmbedComponents } from './embeds.ts';
import type { LinkKind, LinkTarget } from './recordLink.ts';

/** The .NET object a page passes to hear about the editor, as Blazor's DotNetObjectReference. */
export interface DotNetListener {
  invokeMethodAsync(method: string, ...args: unknown[]): Promise<unknown>;
}

export interface MountOptions {
  /** The document to open, in the editor's JSON form, or null for an empty one. */
  content: JSONContent | null;
  /** The Blazor root component registered for each kind of embed. */
  embeds: EmbedComponents;
  /** The editor's accessible name. */
  label: string;
  /** Told when the document changes and when the editor loses focus, so .NET can save it. */
  listener?: DotNetListener | null;
  /** The targets of the links in the document, as .NET describes them. */
  linkTargets?: LinkTarget[];
  /** Whether the listener finds pages and Areas to link to. */
  links?: boolean;
}

/** What .NET holds to work with a mounted editor. */
export interface EditorHandle {
  getContent(): JSONContent;
  /** The document as UTF-8 JSON, which .NET reads as a stream so its size isn't limited by a message's. */
  getContentBytes(): Uint8Array;
  setContent(content: JSONContent): void;
  focus(): void;
  destroy(): void;
}

/** Creates an editor in an element the page reserves for it. */
export function mount(element: HTMLElement, options: MountOptions): EditorHandle {
  const links = options.links ? options.listener ?? null : null;
  const editor = new Editor({
    element,
    extensions: extensions({
      embeds: options.embeds,
      container: element,
      linkTargets: options.linkTargets ?? [],
      findLinkTargets: links ? (query) => links.invokeMethodAsync('FindLinkTargetsFor', query) as Promise<LinkTarget[]> : null,
      describeLinkTarget: links ? (kind: LinkKind, id) => links.invokeMethodAsync('DescribeLinkTargetFor', kind, id) as Promise<LinkTarget | null> : null,
    }),
    content: options.content,
    // The Content Security Policy blocks inline style elements, so the editor's styles are in Avysen.UI's CSS.
    injectCSS: false,
    editorProps: {
      attributes: { 'aria-label': options.label, 'aria-multiline': 'true', role: 'textbox', class: 'document' },
    },
  });

  const listener = options.listener;
  if (listener) {
    // Tiptap's update event comes only when the document changes, not the selection.
    editor.on('update', () => void listener.invokeMethodAsync('Changed'));
    editor.on('blur', () => void listener.invokeMethodAsync('Blurred'));
  }

  return {
    getContent: () => editor.getJSON(),
    getContentBytes: () => new TextEncoder().encode(JSON.stringify(editor.getJSON())),
    // Replacing the document isn't an edit: it isn't undone, and it isn't saved back.
    setContent: (content) => editor.chain().setMeta('addToHistory', false).setContent(content, { emitUpdate: false }).run(),
    focus: () => editor.commands.focus(),
    destroy: () => editor.destroy(),
  };
}
