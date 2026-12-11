// Live embeds: Blazor components mounted into nodes the editor reserves for them (decision 0003). The
// document stores only the node and its settings; the component reads everything else itself through
// the app's services. The island mounts and disposes the component with the node, and leaves the
// node's insides to it.
import { Node, type NodeViewRenderer } from '@tiptap/core';
import type { Node as ProseMirrorNode } from '@tiptap/pm/model';
import { NodeSelection } from '@tiptap/pm/state';

/** The Blazor root component identifiers for each embed node, as the page registered them. */
export interface EmbedComponents {
  taskRef?: string;
  taskQuery?: string;
}

/** What the page tells embeds about itself, such as the Area a task list's "this area" means. */
export interface EmbedContext {
  pageAreaId?: string | null;
}

// Each editor's mounted embeds, to tell them when what they know of the page changes.
const refreshers = new WeakMap<object, Set<() => void>>();

/** Tells an editor's embeds what they now know of the page, such as a new Area. */
export function setEmbedContext(editor: object, context: EmbedContext, change: EmbedContext) {
  Object.assign(context, change);
  refreshers.get(editor)?.forEach((refresh) => refresh());
}

// Each mounted embed that can change its own settings, by the key it was given.
const updaters = new Map<string, (attrs: Record<string, unknown>) => boolean>();
let embedKeys = 0;

/**
 * Changes the settings of the embed with this key, as an edit of the document, so it is saved and can be
 * undone like typing. The island doesn't check them: the host does, when the document is saved.
 */
export function updateEmbed(key: string, attrs: Record<string, unknown>): boolean {
  return updaters.get(key)?.(attrs) ?? false;
}

/** What Blazor's <c>rootComponents.add</c> returns. */
interface RootComponent {
  setParameters(parameters: Record<string, unknown>): Promise<void>;
  dispose(): Promise<void>;
}

interface BlazorGlobal {
  rootComponents: {
    add(element: HTMLElement, identifier: string, parameters: Record<string, unknown>): Promise<RootComponent>;
  };
}

function blazor(): BlazorGlobal {
  const value = (globalThis as { Blazor?: BlazorGlobal }).Blazor;
  if (value === undefined) {
    throw new Error('Blazor has not started.');
  }

  return value;
}

/** Elements inside an embed that take focus, in order. */
const focusable = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

/**
 * A node view that mounts a Blazor root component. ProseMirror ignores what the component renders,
 * and leaves events inside it to it. The component is disposed when the node leaves the view: when
 * it is deleted, moved, or replaced by undo, redo or paste, each of which makes a new view.
 */
function embedView(component: string | null, parameters: (node: ProseMirrorNode, key: string) => Record<string, unknown>): NodeViewRenderer {
  return ({ node, editor, getPos }) => {
    const key = `embed-${++embedKeys}`;
    const dom = document.createElement('div');
    dom.className = 'embed';
    dom.contentEditable = 'false';
    dom.dataset.embed = node.type.name;
    const target = document.createElement('div');
    target.className = 'embed-content';
    dom.append(target);

    let current = node;
    let root: Promise<RootComponent> | null = component === null
      ? null
      : blazor().rootComponents.add(target, component, parameters(node, key));
    updaters.set(key, (attrs) => {
      const position = getPos();
      if (typeof position !== 'number') {
        return false;
      }

      editor.view.dispatch(editor.state.tr.setNodeMarkup(position, undefined, { ...current.attrs, ...attrs }));
      return true;
    });
    const refresh = () => {
      const next = parameters(current, key);
      root = root?.then(async (mounted) => {
        await mounted.setParameters(next);
        return mounted;
      }) ?? null;
    };
    const editorRefreshers = refreshers.get(editor) ?? new Set();
    refreshers.set(editor, editorRefreshers);
    editorRefreshers.add(refresh);

    // Pressing on the embed's frame selects the embed alone, so dragging it moves only the embed. Dragged
    // with a wider selection around it, Chromium would serialise that selection with inline styles,
    // which the Content Security Policy reports.
    dom.addEventListener('mousedown', (event) => {
      const position = getPos();
      if (event.button !== 0 || typeof position !== 'number' || (event.target instanceof globalThis.Node && target.contains(event.target))) {
        return;
      }

      editor.view.dispatch(editor.state.tr.setSelection(NodeSelection.create(editor.state.doc, position)));
    });

    // Only the frame starts a drag. Inside, the component's own text and controls work as they would
    // anywhere else: selecting text in it, or pressing a button, mustn't drag the embed.
    dom.addEventListener('dragstart', (event) => {
      if (event.target instanceof globalThis.Node && target.contains(event.target)) {
        event.preventDefault();
      }
    });

    // Escape inside the embed goes back to the text, with the embed selected.
    dom.addEventListener('keydown', (event) => {
      if (event.key !== 'Escape') {
        return;
      }

      const position = getPos();
      if (typeof position === 'number') {
        event.preventDefault();
        editor.view.dispatch(editor.state.tr.setSelection(NodeSelection.create(editor.state.doc, position)));
        editor.view.focus();
      }
    });

    return {
      dom,
      update(updated) {
        if (updated.type !== current.type) {
          return false;
        }

        if (JSON.stringify(updated.attrs) !== JSON.stringify(current.attrs) && root !== null) {
          const next = parameters(updated, key);
          root = root.then(async (mounted) => {
            await mounted.setParameters(next);
            return mounted;
          });
        }

        current = updated;
        return true;
      },
      selectNode() {
        dom.classList.add('selected');
      },
      deselectNode() {
        dom.classList.remove('selected');
      },
      // Events inside the component are the component's; the editor still handles those on the frame.
      stopEvent(event) {
        return event.target instanceof globalThis.Node && target.contains(event.target);
      },
      ignoreMutation() {
        return true;
      },
      destroy() {
        updaters.delete(key);
        editorRefreshers.delete(refresh);
        void root?.then((mounted) => mounted.dispose());
        root = null;
      },
    };
  };
}

/** Enter on a selected embed moves focus to the first thing in it that takes focus. */
function focusSelectedEmbed(view: { state: { selection: unknown }; nodeDOM(position: number): globalThis.Node | null }): boolean {
  const selection = view.state.selection;
  if (!(selection instanceof NodeSelection) || !selection.node.type.spec.atom) {
    return false;
  }

  const dom = view.nodeDOM(selection.from);
  const first = dom instanceof HTMLElement ? dom.querySelector<HTMLElement>(focusable) : null;
  if (first === null) {
    return false;
  }

  first.focus();
  return true;
}

export interface TaskRefOptions {
  component: string | null;
  /** Creates a task in the page's Area, after asking for its title, and gives its ID; null if none was made. */
  createTask: (() => Promise<string | null>) | null;
}

/** One task, shown live: it opens the task and can complete it. */
export const TaskRef = Node.create<TaskRefOptions>({
  name: 'taskRef',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,

  addOptions() {
    return { component: null, createTask: null };
  },

  addAttributes() {
    return {
      taskId: {
        default: null,
        parseHTML: (element) => element.getAttribute('data-task-id'),
        renderHTML: (attributes) => ({ 'data-task-id': attributes.taskId as string | null }),
      },
    };
  },

  parseHTML() {
    return [{ tag: 'div[data-task-id]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', HTMLAttributes];
  },

  addNodeView() {
    return embedView(this.options.component, (node) => ({ taskId: node.attrs.taskId as string }));
  },

  addKeyboardShortcuts() {
    return { Enter: ({ editor }) => focusSelectedEmbed(editor.view) };
  },
});

export interface TaskQueryOptions {
  component: string | null;
  /** What the page has told embeds, read as each one mounts or refreshes. */
  context: () => EmbedContext;
}

/** A live list of tasks, by the settings of the task filter. The document stores the settings, never the tasks. */
export const TaskQuery = Node.create<TaskQueryOptions>({
  name: 'taskQuery',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,

  addOptions() {
    return { component: null, context: () => ({}) };
  },

  addAttributes() {
    const attribute = (name: string, fallback: unknown) => ({
      default: fallback,
      parseHTML: (element: HTMLElement) => {
        const value = element.getAttribute(`data-${name}`);
        return value === null ? fallback : typeof fallback === 'boolean' ? value === 'true' : value;
      },
      renderHTML: (attributes: Record<string, unknown>) => ({ [`data-${name}`]: String(attributes[name]) }),
    });
    return {
      area: attribute('area', 'this'),
      subAreas: attribute('subAreas', true),
      status: attribute('status', 'open'),
      due: attribute('due', 'any'),
      priority: attribute('priority', 'any'),
    };
  },

  parseHTML() {
    return [{ tag: 'div[data-task-query]' }];
  },

  renderHTML({ HTMLAttributes }) {
    return ['div', { ...HTMLAttributes, 'data-task-query': '' }];
  },

  addNodeView() {
    const context = this.options.context;
    return embedView(this.options.component, (node, key) => ({
      area: node.attrs['area'],
      subAreas: node.attrs['subAreas'],
      status: node.attrs['status'],
      due: node.attrs['due'],
      priority: node.attrs['priority'],
      pageAreaId: context().pageAreaId ?? null,
      embedKey: key,
    }));
  },

  addKeyboardShortcuts() {
    return { Enter: ({ editor }) => focusSelectedEmbed(editor.view) };
  },
});
