// Virtualize stands in for the rows it hasn't drawn with a spacer above and below, sized by a style attribute.
// The Content Security Policy blocks style attributes but not styles set by script, so this sets the same height.
//
// Rows differ in height, so a spacer is rarely exactly as high as the rows it replaces. When one changes, this
// scrolls by the difference, so that what the user is looking at stays where it is. A list whose rows are all
// the same height, in a scroller of its own, has no need of that.

const lists = new Set();

// The first row in view, and how far it is down the page.
let anchor = null;

export function sizeSpacers(list, holdPlace = true) {
  // The list can be gone by the time this runs, if the user has moved on.
  if (!list) {
    return;
  }

  // They stand in for rows and are not rows themselves, which a screen reader would otherwise count.
  spacers(list).forEach((spacer) => spacer.setAttribute("role", "none"));
  spacers(list).forEach((spacer) => size(list, spacer));

  // A list in a scroller of its own doesn't move the page, and the page doesn't move it.
  if (!holdPlace) {
    new MutationObserver((changes) => changes.forEach((change) => size(list, change.target)))
      .observe(list, { attributeFilter: ["style"], subtree: true });
    return;
  }

  if (lists.size === 0) {
    document.addEventListener("scroll", findAnchor, { passive: true });
  }

  lists.add(list);
  findAnchor();

  new MutationObserver((changes) => {
    changes.forEach((change) => size(list, change.target));
    holdAnchor();
  }).observe(list, { attributeFilter: ["style"], subtree: true });
}

function spacers(list) {
  return list.querySelectorAll(":scope > [style]");
}

function size(list, spacer) {
  // Only the spacers are sized. A style set by script on something inside a row, such as a menu's max-height, is not.
  if (spacer.parentElement !== list) {
    return;
  }

  const height = /height:\s*([\d.]+px)/.exec(spacer.getAttribute("style") ?? "")?.[1];
  // Setting it changes the attribute, which comes back here: do nothing when it's already right.
  if (height && spacer.style.height !== height) {
    spacer.style.height = height;
  }
}

function findAnchor() {
  anchor = null;
  for (const list of lists) {
    if (!list.isConnected) {
      lists.delete(list);
      continue;
    }

    const row = [...list.children].find((child) => !child.hasAttribute("style") && child.getBoundingClientRect().top >= 0);
    const top = row?.getBoundingClientRect().top;
    if (row && top < innerHeight && (!anchor || top + scrollY < anchor.top)) {
      anchor = { row, top: top + scrollY };
    }
  }

  if (lists.size === 0) {
    document.removeEventListener("scroll", findAnchor);
  }
}

function holdAnchor() {
  if (scrollY > 0 && anchor?.row.isConnected) {
    const moved = anchor.row.getBoundingClientRect().top + scrollY - anchor.top;
    if (Math.abs(moved) >= 1) {
      scrollBy({ top: moved, behavior: "instant" });
    }
  }

  findAnchor();
}
