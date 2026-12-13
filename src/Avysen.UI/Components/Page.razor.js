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
