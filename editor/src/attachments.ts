// Images and files in a page. The island hands each file to .NET as a stream, so a large one never has to
// fit in one message; .NET stores it, checks it and gives back its ID before anything is inserted, so the
// document never refers to a file that isn't there. The document holds only the ID, and the name to show.
import { Extension, Node, type Editor } from '@tiptap/core';
import { NodeSelection, Plugin, PluginKey } from '@tiptap/pm/state';
import { hasText } from './markup.ts';
import { recordId } from './recordLink.ts';

/** A file .NET has stored, as the island inserts it. */
export interface StoredAttachment {
  id: string;
  /** Whether it shows as an image; anything else is offered as a download. */
  image: boolean;
  name: string;
}

export interface AttachmentOptions {
  /** Stores a file and gives what to insert, or null if it wasn't stored; without it, files can't be added. */
  upload: ((file: File) => Promise<StoredAttachment | null>) | null;
  /** Says that a file is too large, without sending it. */
  refuse: ((file: File) => void) | null;
  /** The largest file that may be sent, in bytes. */
  maxSize: number;
}

/** Where an attachment's bytes are served; relative, so it follows the app's base address. */
export const attachmentHref = (id: string) => `attachments/${encodeURIComponent(id)}`;

/** Files the user chose, as a list. */
const listOf = (files: FileList | null | undefined) => (files ? Array.from(files) : []);

/**
 * Stores each file in turn and inserts what was stored at a position, as one block after another. A file
 * over the limit is refused before any of it is sent.
 */
export async function addFiles(editor: Editor, files: File[], position?: number): Promise<number> {
  const options = attachmentOptionsOf(editor);
  const upload = options?.upload;
  if (!options || !upload || files.length === 0) {
    return 0;
  }

  const nodes = [];
  for (const file of files) {
    if (file.size > options.maxSize) {
      options.refuse?.(file);
      continue;
    }

    const stored = await upload(file);
    if (stored !== null) {
      nodes.push(stored.image
        ? { type: 'image', attrs: { id: stored.id, alt: stored.name } }
        : { type: 'attachment', attrs: { id: stored.id, name: stored.name } });
    }
  }

  if (nodes.length > 0 && !editor.isDestroyed) {
    const at = position ?? editor.state.selection.from;
    editor.chain().focus().insertContentAt(Math.min(at, editor.state.doc.content.size), nodes).run();
  }

  return nodes.length;
}

/**
 * Opens the system's file chooser and adds what is chosen where the selection is. The input is in the page, hidden,
 * until the chooser closes, so nothing collects it while the chooser is open.
 */
export function chooseFiles(editor: Editor) {
  const input = document.createElement('input');
  input.type = 'file';
  input.multiple = true;
  input.hidden = true;
  input.addEventListener('change', () => {
    input.remove();
    void addFiles(editor, listOf(input.files));
  });
  input.addEventListener('cancel', () => input.remove());
  editor.view.dom.parentElement?.append(input);
  input.click();
}

function attachmentOptionsOf(editor: Editor): AttachmentOptions | undefined {
  return editor.extensionManager.extensions.find((extension) => extension.name === 'attachments')?.options as AttachmentOptions | undefined;
}

/** Whether files can be added in this editor. */
export const canAddFiles = (editor: Editor) => typeof attachmentOptionsOf(editor)?.upload === 'function';

/** Pasted and dropped files: stored, then inserted where they were pasted or dropped. */
export const Attachments = Extension.create<AttachmentOptions>({
  name: 'attachments',

  addOptions() {
    return { upload: null, refuse: null, maxSize: 0 };
  },

  addProseMirrorPlugins() {
    const editor = this.editor;
    const enabled = () => canAddFiles(editor);
    return [
      new Plugin({
        key: new PluginKey('attachments'),
        props: {
          handlePaste(_view, event) {
            const files = listOf(event.clipboardData?.files);
            // Word and spreadsheets put a picture of what was copied beside its text: the text is what's meant.
            if (files.length === 0 || !enabled() || hasText(event.clipboardData?.getData('text/html') ?? '')) {
              return false;
            }

            event.preventDefault();
            void addFiles(editor, files);
            return true;
          },
          handleDrop(view, event, _slice, moved) {
            const files = listOf(event.dataTransfer?.files);
            if (moved || files.length === 0 || !enabled()) {
              return false;
            }

            event.preventDefault();
            const at = view.posAtCoords({ left: event.clientX, top: event.clientY });
            void addFiles(editor, files, at?.pos);
            return true;
          },
        },
      }),
    ];
  },
});

/** An image added to the page, shown from the app's attachments route. */
export const Image = Node.create({
  name: 'image',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,

  addAttributes() {
    return {
      id: { default: null, parseHTML: (element) => element.getAttribute('data-attachment-id') },
      alt: { default: '', parseHTML: (element) => element.getAttribute('alt') ?? '' },
    };
  },

  // Only images that are already Avysen's: an image pasted from elsewhere is a file to add, not an address.
  parseHTML() {
    return [{ tag: 'img[data-attachment-id]', getAttrs: (element) => (recordId.test(element.getAttribute('data-attachment-id') ?? '') ? null : false) }];
  },

  renderHTML({ node }) {
    const id = String(node.attrs['id']);
    return ['img', { class: 'attachment-image', src: attachmentHref(id), alt: String(node.attrs['alt'] ?? ''), 'data-attachment-id': id, draggable: 'false' }];
  },
});

/** Any other file added to the page, offered as a download under its name. */
export const Attachment = Node.create({
  name: 'attachment',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,

  addAttributes() {
    return {
      id: { default: null, parseHTML: (element) => element.getAttribute('data-attachment-id') },
      name: { default: null, parseHTML: (element) => element.getAttribute('data-name') },
    };
  },

  parseHTML() {
    return [{
      tag: 'div[data-attachment-id][data-name]',
      getAttrs: (element) => (recordId.test(element.getAttribute('data-attachment-id') ?? '') && (element.getAttribute('data-name') ?? '') !== '' ? null : false),
    }];
  },

  renderHTML({ node }) {
    const id = String(node.attrs['id']);
    const name = String(node.attrs['name']);
    // The download attribute keeps Blazor's router from taking the click, and the host sends the file as a
    // download whatever it is.
    return ['div', { class: 'attachment', 'data-attachment-id': id, 'data-name': name },
      ['a', { href: attachmentHref(id), download: name, draggable: 'false' }, name]];
  },

  // Enter on a selected file downloads it, as a click does.
  addKeyboardShortcuts() {
    return {
      Enter: ({ editor }) => {
        const selection = editor.state.selection;
        if (!(selection instanceof NodeSelection) || selection.node.type.name !== this.name) {
          return false;
        }

        const dom = editor.view.nodeDOM(selection.from);
        const link = dom instanceof HTMLElement ? dom.querySelector('a') : null;
        link?.click();
        return link !== null;
      },
    };
  },
});
