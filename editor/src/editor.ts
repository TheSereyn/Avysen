// The editor island's entry point, loaded by Blazor as a JavaScript module. It holds no application
// logic: .NET owns every state change, and the island only edits text and reports it (decision 0003).
import { Editor } from '@tiptap/core';
import { extensions } from './extensions.ts';

/** Creates an editor in an element the page reserves for it. */
export function mount(element: HTMLElement): Editor {
  return new Editor({
    element,
    extensions: extensions(),
    // The Content Security Policy blocks inline style elements, so the editor's styles are in Avysen.UI's CSS.
    injectCSS: false,
  });
}
