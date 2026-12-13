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
