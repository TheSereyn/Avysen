// Keeps the browser from scrolling the margin when the keys that move around a tree are pressed on one of its
// rows, which Blazor can't do for some keys and not others, and brings a row into view, and focuses it, drawn or not.

const treeKeys = new Set(["ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Home", "End"]);

export function watchKeys(tree) {
  // The tree can be gone by the time this runs, if the user has moved on.
  if (!tree?.isConnected) {
    return;
  }

  tree.addEventListener("keydown", (event) => {
    if (treeKeys.has(event.key) && !event.altKey && !event.ctrlKey && !event.metaKey && event.target.getAttribute("role") === "treeitem") {
      event.preventDefault();
    }
  });
}

// The ID of the row that has focus, or has something in it that does, such as its menu button. Null when focus is elsewhere.
export function focusedRow(tree) {
  const row = document.activeElement?.closest('[role="treeitem"]');
  return row && tree?.contains(row) ? row.dataset.id : null;
}

// A row that is out of view isn't in the page. Rows are all the same height, so scrolling to where it will be makes
// the list draw it, which takes a moment as it is asked for from the server.
export async function focusRow(tree, index, id) {
  (await showRow(tree, index, id))?.focus();
}

// Scrolls the margin so that the open item is in view, if it isn't already.
export async function revealRow(tree, index, id) {
  await showRow(tree, index, id);
}

async function showRow(tree, index, id) {
  // The tree can be gone by the time this runs, if the user has moved on.
  if (!tree?.isConnected) {
    return null;
  }

  const scroller = scrollParent(tree);
  let row = findRow(tree, id);
  if (!row) {
    const list = tree.querySelector(".virtual-list");
    const height = tree.querySelector('[role="treeitem"]')?.parentElement.offsetHeight ?? 34;
    // The list's full height is set as its spacers are sized, which can be after this is called, so try again.
    for (let wait = 0; wait < 40 && !row && tree.isConnected; wait++) {
      const top = list.getBoundingClientRect().top - scroller.getBoundingClientRect().top + scroller.scrollTop + index * height;
      scroller.scrollTop = top - (scroller.clientHeight - height) / 2;
      await new Promise((resolve) => setTimeout(resolve, 25));
      row = findRow(tree, id);
    }
  }

  if (row) {
    const view = scroller.getBoundingClientRect();
    const box = row.getBoundingClientRect();
    if (box.top < view.top) {
      scroller.scrollTop -= view.top - box.top;
    } else if (box.bottom > view.bottom) {
      scroller.scrollTop += box.bottom - view.bottom;
    }
  }

  return row;
}

function findRow(tree, id) {
  return tree.querySelector(`[role="treeitem"][data-id="${id}"]`);
}

function scrollParent(element) {
  for (let parent = element.parentElement; parent; parent = parent.parentElement) {
    if (/auto|scroll/.test(getComputedStyle(parent).overflowY)) {
      return parent;
    }
  }

  return document.scrollingElement;
}
