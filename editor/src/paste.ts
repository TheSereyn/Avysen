// Pasted HTML, made safe before the editor reads it. The editor keeps only what its schema knows, but it reads
// pasted markup in a document under the page's Content Security Policy, which reports every style attribute,
// and it shows the text inside elements it doesn't know, such as a frame's. So the markup is first read here,
// in a document where nothing loads, runs or is reported (markup.ts). What is dropped goes with its text,
// formatting written as styles becomes the matching elements, and images written into the markup as data
// become files, stored as attachments like any pasted file. Remote images are never fetched.
import { Extension, type Editor } from '@tiptap/core';
import { Plugin, PluginKey } from '@tiptap/pm/state';
import { addFiles } from './attachments.ts';
import { hasText, parseMarkup } from './markup.ts';
import { recordId } from './recordLink.ts';

/** Elements dropped with everything in them: active, embedded or form content, which a page never holds. */
export const droppedElements = [
  'applet', 'area', 'audio', 'base', 'button', 'canvas', 'datalist', 'dialog', 'embed', 'frame', 'frameset', 'head',
  'iframe', 'input', 'link', 'map', 'math', 'meta', 'noembed', 'noframes', 'noscript', 'object', 'option', 'param',
  'picture', 'portal', 'script', 'select', 'slot', 'source', 'style', 'svg', 'template', 'textarea', 'title', 'track',
  'video',
];

/** The image types the host shows, by their data address's type. */
const imageTypes: Record<string, string> = { 'image/png': 'png', 'image/jpeg': 'jpg', 'image/gif': 'gif', 'image/webp': 'webp' };

/** Formatting a style attribute gives, as the editor's marks and cell alignment. */
export interface StyleFormatting {
  bold?: boolean;
  italic?: boolean;
  strike?: boolean;
  align?: 'left' | 'center' | 'right';
}

/** Reads the formatting the editor keeps from a style attribute; anything else in it is ignored. */
export function formattingOf(style: string): StyleFormatting {
  const formatting: StyleFormatting = {};
  for (const declaration of style.split(';')) {
    const colon = declaration.indexOf(':');
    if (colon < 0) {
      continue;
    }

    const property = declaration.slice(0, colon).trim().toLowerCase();
    const value = declaration.slice(colon + 1).replace(/!important/i, '').trim().toLowerCase();
    if (property === 'font-weight') {
      const weight = value === 'bold' || value === 'bolder' ? 700 : value === 'normal' || value === 'lighter' ? 400 : Number(value);
      if (Number.isFinite(weight) && weight > 0) {
        formatting.bold = weight >= 600;
      }
    } else if (property === 'font-style') {
      formatting.italic = value === 'italic' || value.startsWith('oblique');
    } else if ((property === 'text-decoration' || property === 'text-decoration-line') && value.includes('line-through')) {
      formatting.strike = true;
    } else if (property === 'text-align' && (value === 'left' || value === 'center' || value === 'right')) {
      formatting.align = value;
    }
  }

  return formatting;
}

/** Whether an address is one a page may link to: only the web's. */
export const isWebAddress = (href: string) => /^https?:\/\//i.test(href.trim());

/** An image written into markup as data, as a file to store; null for anything else, remote addresses included. */
export function fileFromDataAddress(address: string, index: number): File | null {
  const match = /^data:(image\/[a-z]+);base64,([a-z0-9+/=\s]+)$/i.exec(address.trim());
  const type = match?.[1]?.toLowerCase();
  const extension = type ? imageTypes[type] : undefined;
  if (!match?.[2] || !type || !extension) {
    return null;
  }

  try {
    const bytes = Uint8Array.from(atob(match[2].replace(/\s/g, '')), (character) => character.charCodeAt(0));
    return new File([bytes], `Pasted image${index > 0 ? ` ${index + 1}` : ''}.${extension}`, { type });
  } catch {
    return null;
  }
}

/** Elements whose children must be of particular kinds, so formatting is never wrapped around them. */
const structural = new Set(['colgroup', 'dl', 'ol', 'table', 'tbody', 'tfoot', 'thead', 'tr', 'ul']);

/** Puts an element's children in a new element of a kind, inside it, so a block stays a block. */
function wrapChildren(element: Element, tag: string) {
  if (structural.has(element.tagName.toLowerCase())) {
    return;
  }

  const wrapper = element.ownerDocument.createElement(tag);
  wrapper.append(...element.childNodes);
  element.append(wrapper);
}

/** Puts an element's children where it is, and removes it. */
function unwrap(element: Element) {
  element.replaceWith(...element.childNodes);
}

/** Markup as the editor may read it, and the images in it to store. */
export interface CleanPaste {
  html: string;
  images: File[];
}

/** Cleans pasted markup; it needs a browser's DOMParser. */
export function cleanPastedHtml(html: string): CleanPaste {
  const body = parseMarkup(html).body;
  body.querySelectorAll(droppedElements.join(',')).forEach((element) => element.remove());

  // An image is kept only as one of Avysen's own, copied from a page; one written in as data is stored instead.
  const images: File[] = [];
  body.querySelectorAll('img').forEach((image) => {
    const file = image.hasAttribute('data-attachment-id') ? null : fileFromDataAddress(image.getAttribute('src') ?? '', images.length);
    if (file) {
      images.push(file);
    }

    if (file || !recordId.test(image.getAttribute('data-attachment-id') ?? '')) {
      image.remove();
    }
  });

  for (const element of Array.from(body.querySelectorAll('*'))) {
    const formatting = formattingOf(element.getAttribute('style') ?? '');
    for (const attribute of Array.from(element.attributes)) {
      if (attribute.name === 'style' || attribute.name.toLowerCase().startsWith('on') || attribute.name === 'src' || attribute.name === 'srcset') {
        element.removeAttribute(attribute.name);
      }
    }

    const tag = element.tagName.toLowerCase();
    if (tag === 'a' && !isWebAddress(element.getAttribute('href') ?? '')) {
      element.removeAttribute('href');
    }

    // Bold or italic elements that a style makes plain, as Google Docs wraps what it copies in, are plain.
    if (((tag === 'b' || tag === 'strong') && formatting.bold === false) || ((tag === 'i' || tag === 'em') && formatting.italic === false)) {
      unwrap(element);
      continue;
    }

    if ((tag === 'td' || tag === 'th') && formatting.align && !element.hasAttribute('align')) {
      element.setAttribute('align', formatting.align);
    }

    if (formatting.bold) {
      wrapChildren(element, 'strong');
    }

    if (formatting.italic) {
      wrapChildren(element, 'em');
    }

    if (formatting.strike) {
      wrapChildren(element, 's');
    }
  }

  return { html: body.innerHTML, images };
}

/** Whether the markup, not the files beside it, is what gets pasted or dropped: as the attachments plugin decides. */
const markupIsPasted = (data: DataTransfer | null | undefined) =>
  (data?.files.length ?? 0) === 0 || hasText(data?.getData('text/html') ?? '');

/** Cleans pasted and dropped markup before the editor reads it, and stores its images once the rest is in. */
export const PasteCleanup = Extension.create({
  name: 'pasteCleanup',

  addProseMirrorPlugins() {
    const editor: Editor = this.editor;
    // The images in the markup last read: kept until the paste or drop is handled, and stored only if the
    // markup is what goes in, so an image that is also among the files isn't stored twice.
    let images: File[] = [];
    const storeImages = (data: DataTransfer | null | undefined) => {
      const files = images;
      images = [];
      if (files.length > 0 && markupIsPasted(data)) {
        // After the paste's own change, so the images follow what was pasted with them.
        setTimeout(() => void addFiles(editor, files), 0);
      }

      return false;
    };

    return [
      new Plugin({
        key: new PluginKey('pasteCleanup'),
        props: {
          transformPastedHTML(html) {
            const clean = cleanPastedHtml(html);
            images = clean.images;
            return clean.html;
          },
          handlePaste: (_view, event) => storeImages(event.clipboardData),
          handleDrop: (_view, event) => storeImages(event.dataTransfer),
        },
      }),
    ];
  },
});
