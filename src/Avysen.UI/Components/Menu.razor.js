// A menu is fixed to the window so that nothing around its button can cut it off. This puts it just below the button,
// level with its left edge, or above the button if there isn't room below, or over it if there is room on neither side,
// and keeps it inside the window. It sets the
// position from script because the Content Security Policy blocks style attributes but not styles set by script.

const gap = 4;
const margin = 8;

export function place(list, anchor) {
  // Either can be gone by the time this runs, if the user has moved on.
  if (!list || !anchor) {
    return;
  }

  position(list, anchor);
  list.dataset.placed = "";

  // The window can change size while the menu is open.
  const reposition = () => {
    if (list.isConnected) {
      position(list, anchor);
    } else {
      removeEventListener("resize", reposition);
    }
  };
  addEventListener("resize", reposition);
}

function position(list, anchor) {
  const view = document.documentElement;
  const button = anchor.getBoundingClientRect();

  list.style.maxHeight = "";
  const width = list.offsetWidth;
  const height = list.offsetHeight;

  const below = view.clientHeight - margin - button.bottom - gap;
  const above = button.top - margin - gap;
  const roomInWindow = view.clientHeight - 2 * margin;

  let top;
  if (height <= below) {
    top = button.bottom + gap;
  } else if (height <= above) {
    top = button.top - gap - height;
  } else {
    // Room on neither side, which is so for a menu opened low in a short window or with large text: it goes over its button,
    // as far down as it can without leaving the window, rather than being cut short to the room beside it. Only a menu
    // taller than the window itself scrolls, and then it has all of the window.
    top = Math.max(margin, Math.min(button.bottom + gap, view.clientHeight - margin - height));
  }

  list.style.maxHeight = `${Math.max(roomInWindow, 0)}px`;
  list.style.top = `${top}px`;
  list.style.left = `${Math.max(margin, Math.min(button.left, view.clientWidth - margin - width))}px`;
}

// Focuses the first of the buttons that match the selector that is on show. A menu whose row has been drawn anew, such
// as an area that was moved, is a different element from the one that opened a dialog, found by what it is for.
export function focusVisible(selector) {
  for (const button of document.querySelectorAll(selector)) {
    if (button.getClientRects().length > 0) {
      button.focus();
      return;
    }
  }
}
