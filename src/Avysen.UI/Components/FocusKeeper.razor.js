// Keeps focus in a list when the row that has it is taken away. A browser drops focus to the document when the
// focused element leaves the page, without saying so, so this notices that the row has gone and that nothing else has
// focus, and puts focus on the next row, or else the previous one, or else a fallback.

const watchers = new WeakMap();

export function watch(container, rowSelector, targetSelector, fallbackSelector) {
  unwatch(container);

  // The list can be gone by the time this runs, if the user has moved on.
  if (!container?.isConnected) {
    return;
  }

  // The rows as they were when focus was last in the list, in the order they are on the page, and which had it.
  let rows = [];
  let focused = -1;

  const snapshot = () => {
    rows = [...container.querySelectorAll(rowSelector)];
    focused = rows.findIndex((row) => row.contains(document.activeElement));
  };

  const lost = () => !document.activeElement || document.activeElement === document.body;

  // Focus that moves on to something else has not been lost.
  const leave = (event) => {
    if (event.relatedTarget && !container.contains(event.relatedTarget)) {
      focused = -1;
    }
  };

  container.addEventListener("focusin", snapshot);
  container.addEventListener("focusout", leave);

  const observer = new MutationObserver(() => {
    if (focused >= 0 && !rows[focused].isConnected) {
      // Focus is somewhere on purpose, such as a dialog, if it hasn't fallen to the document.
      if (!lost()) {
        focused = -1;
        return;
      }

      const row = rows.slice(focused + 1).find((candidate) => candidate.isConnected) ?? rows.slice(0, focused).reverse().find((candidate) => candidate.isConnected);
      const target = row?.querySelector(targetSelector) ?? (fallbackSelector ? container.querySelector(fallbackSelector) : null);
      focused = -1;
      target?.focus();
    } else if (container.contains(document.activeElement)) {
      // Rows have been added or moved, so the places in the list have changed.
      snapshot();
    }
  });
  observer.observe(container, { childList: true, subtree: true });

  watchers.set(container, () => {
    container.removeEventListener("focusin", snapshot);
    container.removeEventListener("focusout", leave);
    observer.disconnect();
  });
}

export function unwatch(container) {
  watchers.get(container)?.();
  watchers.delete(container);
}
