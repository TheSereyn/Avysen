import type { AnyExtension } from '@tiptap/core';
import Document from '@tiptap/extension-document';
import Paragraph from '@tiptap/extension-paragraph';
import Text from '@tiptap/extension-text';

/** The extensions every Avysen editor uses. Their node and mark types are the document schema. */
export function extensions(): AnyExtension[] {
  return [Document, Paragraph, Text];
}
