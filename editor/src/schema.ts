// The editor's schema described as data, for the test that checks it against the host's (editor/schema.json).
import { getSchema } from '@tiptap/core';
import { extensions } from './extensions.ts';
import { limits } from './limits.ts';

/** The version of the document schema the editor writes. The host's DocumentSchema.Version mirrors it. */
export const schemaVersion = 1;

/** The limits, each node's attributes with their defaults, content expression, groups and marks, and each mark's attributes. */
export function describeSchema(): unknown {
  const schema = getSchema(extensions());
  const attrs = (specs: Record<string, { default?: unknown }> | undefined) =>
    Object.fromEntries(Object.entries(specs ?? {}).map(([name, spec]) => [name, spec.default ?? null]));
  const nodes = Object.fromEntries(Object.entries(schema.nodes).map(([name, type]) => [name, {
    attrs: attrs(type.spec.attrs),
    content: type.spec.content ?? '',
    group: type.spec.group ?? '',
    ...(type.spec.marks === undefined ? {} : { marks: type.spec.marks }),
  }]));
  const marks = Object.fromEntries(Object.entries(schema.marks).map(([name, type]) => [name, { attrs: attrs(type.spec.attrs) }]));
  return { version: schemaVersion, limits, nodes, marks };
}
