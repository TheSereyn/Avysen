// Reading pasted or dropped markup. DOMParser makes a document in which nothing loads or runs and, unlike the
// documents the editor reads markup in, style attributes aren't reported by the Content Security Policy. A base
// element is, so it is taken out first: in markup as text, any "<base" that isn't a tag is written &lt;base.

/** Markup as a document to read, never shown. */
export const parseMarkup = (html: string) => new DOMParser().parseFromString(html.replace(/<base\b[^>]*>/gi, ''), 'text/html');

/**
 * Whether pasted markup holds any text. Markup that holds only pictures, as a browser gives with a copied image, is
 * pasted as its files.
 */
export const hasText = (html: string) => html !== '' && (parseMarkup(html).body.textContent ?? '').trim() !== '';
