// Helpers for a page whose navigation can be a drawer.

// Says when the window grows wide enough for the margin to hold the navigation, which is when a drawer is no longer
// one. It is the same width as the page's styles use, in ems so that larger text counts as a narrower window.
export function watchLayout(page) {
  const wide = matchMedia("(min-width: 56.25em)");
  const check = () => {
    if (wide.matches) {
      page.invokeMethodAsync("LeftDrawerMode");
    }
  };

  wide.addEventListener("change", check);
  // This is called as the drawer opens, after a round trip, so the window may have grown in the meantime.
  check();
}

// Moves focus into a drawer that has just opened: to the one place in it that can be tabbed to, such as a tree's row.
// A list that was hidden hasn't drawn its rows yet, which it does as the drawer shows, so this waits a moment for them.
export async function focusFirst(panel) {
  for (let wait = 0; wait < 40 && panel?.isConnected; wait++) {
    const target = panel.querySelector('[tabindex="0"], a[href], button:not([disabled])');
    if (target) {
      target.focus();
      return;
    }

    await new Promise((resolve) => setTimeout(resolve, 25));
  }
}

// Gives focus to the drawer's button, but only if focus has been lost: it is nowhere, or it was in the drawer that has
// just closed. A page that has taken focus itself, such as a new page in its title, keeps it.
export function focusIfLost(toggleHost, panel) {
  const focused = document.activeElement;
  if (!focused || focused === document.body || panel?.contains(focused)) {
    toggleHost?.querySelector("button")?.focus();
  }
}

// Makes everything outside the drawer inert while it is open, as a Dialog does for the app: the keyboard can't reach it
// and screen readers skip it. That is each sibling of the drawer and of every element it is inside, up to the document,
// except the scrim, which closes it by a click, and live regions, which have to go on announcing. Whatever was inert
// already is left alone, and left inert by release.
const keep = ".scrim, [role=status], [role=alert], script, style, link";
let inerted = [];

export function makeModal(panel) {
  release();
  // The drawer can be gone by the time this runs, if the user has moved on.
  if (!panel?.isConnected) {
    return;
  }

  for (let node = panel; node.parentElement; node = node.parentElement) {
    for (const sibling of node.parentElement.children) {
      if (sibling !== node && !sibling.inert && !sibling.matches(keep)) {
        sibling.inert = true;
        inerted.push(sibling);
      }
    }
  }
}

export function release() {
  for (const element of inerted) {
    element.inert = false;
  }

  inerted = [];
}
