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
function embedView(component: string | null, parameters: (node: ProseMirrorNode) => Record<string, unknown>): NodeViewRenderer {
  return ({ node, editor, getPos }) => {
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
      : blazor().rootComponents.add(target, component, parameters(node));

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
          const next = parameters(updated);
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

/** One task, shown live (issue #150 builds on it). */
export const TaskRef = Node.create<{ component: string | null }>({
  name: 'taskRef',
  group: 'block',
  atom: true,
  selectable: true,
  draggable: true,

  addOptions() {
    return { component: null };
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
