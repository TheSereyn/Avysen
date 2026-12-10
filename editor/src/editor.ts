// The editor island's entry point, loaded by Blazor as a JavaScript module. It holds no application
// logic: .NET owns every state change, and the island only edits text and reports it (decision 0003).
import { Editor, type JSONContent } from '@tiptap/core';
import { extensions } from './extensions.ts';
import type { EmbedComponents } from './embeds.ts';

export interface MountOptions {
  /** The document to open, in the editor's JSON form, or null for an empty one. */
  content: JSONContent | null;
  /** The Blazor root component registered for each kind of embed. */
  embeds: EmbedComponents;
  /** The editor's accessible name. */
  label: string;
}

/** What .NET holds to work with a mounted editor. */
export interface EditorHandle {
  getContent(): JSONContent;
  setContent(content: JSONContent): void;
  focus(): void;
  destroy(): void;
}

/** Creates an editor in an element the page reserves for it. */
export function mount(element: HTMLElement, options: MountOptions): EditorHandle {
  const editor = new Editor({
    element,
    extensions: extensions({ embeds: options.embeds }),
    content: options.content,
    // The Content Security Policy blocks inline style elements, so the editor's styles are in Avysen.UI's CSS.
    injectCSS: false,
    editorProps: {
      attributes: { 'aria-label': options.label, 'aria-multiline': 'true', role: 'textbox', class: 'document' },
    },
  });

  return {
    getContent: () => editor.getJSON(),
    // Replacing the document isn't something to undo back out of.
    setContent: (content) => editor.chain().setMeta('addToHistory', false).setContent(content).run(),
    focus: () => editor.commands.focus(),
    destroy: () => editor.destroy(),
  };
}
