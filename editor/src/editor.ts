// The editor island's entry point, loaded by Blazor as a JavaScript module. It holds no application
// logic: .NET owns every state change, and the island only edits text and reports it (decision 0003).
import { Editor, type JSONContent } from '@tiptap/core';
import { extensions } from './extensions.ts';
import { setEmbedContext, type EmbedComponents, type EmbedContext } from './embeds.ts';
export { updateEmbed } from './embeds.ts';
import type { StoredAttachment } from './attachments.ts';
import type { LinkKind, LinkTarget } from './recordLink.ts';

/** The .NET object a page passes to hear about the editor, as Blazor's DotNetObjectReference. */
export interface DotNetListener {
  invokeMethodAsync(method: string, ...args: unknown[]): Promise<unknown>;
}

export interface MountOptions {
  /** The document to open, as JSON text, or null for an empty one. */
  content: string | null;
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
  /** What embeds are told about the page. */
  embedContext?: EmbedContext;
  /** Whether the listener creates tasks for "Create task here". */
  tasks?: boolean;
  /** The largest file the listener stores, in bytes; without it, files can't be added. */
  maxFileSize?: number | null;
}

interface DotNetStreams {
  createJSStreamReference(data: Blob): unknown;
}

/** Blazor's DotNet global, which sends a file to .NET as a stream rather than in one message. */
function dotNet(): DotNetStreams {
  const value = (globalThis as { DotNet?: DotNetStreams }).DotNet;
  if (value === undefined) {
    throw new Error('Blazor has not started.');
  }

  return value;
}

/** What .NET holds to work with a mounted editor. */
export interface EditorHandle {
  getContent(): JSONContent;
  /** The document as UTF-8 JSON, which .NET reads as a stream so its size isn't limited by a message's. */
  getContentBytes(): Uint8Array;
  /** Opens another document, given as JSON text. */
  setContent(content: string): void;
  /** Tells the embeds what they now know of the page, such as a new Area. */
  setEmbedContext(change: EmbedContext): void;
  focus(): void;
  destroy(): void;
}

/** Creates an editor in an element the page reserves for it. */
export function mount(element: HTMLElement, options: MountOptions): EditorHandle {
  const links = options.links ? options.listener ?? null : null;
  const tasks = options.tasks ? options.listener ?? null : null;
  const files = options.maxFileSize ? options.listener ?? null : null;
  // One object, which embeds read when they mount, and which changes in place.
  const embedContext: EmbedContext = { ...options.embedContext };
  const editor = new Editor({
    element,
    extensions: extensions({
      embeds: options.embeds,
      container: element,
      linkTargets: options.linkTargets ?? [],
      embedContext,
      createTask: tasks ? () => tasks.invokeMethodAsync('CreateTaskHere') as Promise<string | null> : null,
      findLinkTargets: links ? (query) => links.invokeMethodAsync('FindLinkTargetsFor', query) as Promise<LinkTarget[]> : null,
      describeLinkTarget: links ? (kind: LinkKind, id) => links.invokeMethodAsync('DescribeLinkTargetFor', kind, id) as Promise<LinkTarget | null> : null,
      uploadFile: files
        ? (file) => files.invokeMethodAsync('AttachFileFor', dotNet().createJSStreamReference(file), file.name, file.type, file.size) as Promise<StoredAttachment | null>
        : null,
      refuseFile: files ? (file) => void files.invokeMethodAsync('RefuseFile', file.name) : null,
      maxFileSize: options.maxFileSize ?? 0,
    }),
    content: options.content === null ? null : (JSON.parse(options.content) as JSONContent),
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
    setContent: (content) => editor.chain().setMeta('addToHistory', false).setContent(JSON.parse(content) as JSONContent, { emitUpdate: false }).run(),
    setEmbedContext: (change) => setEmbedContext(editor, embedContext, change),
    focus: () => editor.commands.focus(),
    destroy: () => editor.destroy(),
  };
}
