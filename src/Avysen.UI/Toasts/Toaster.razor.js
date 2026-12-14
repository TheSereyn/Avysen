// Keeps focus in the page when a toast has been used. A toast is reached by Tab, and when it goes, whether its
// action was chosen, it was dismissed or it timed out, the button that had focus goes with it, and focus would fall
// to the document. This remembers where focus came from and puts it back.

let returnTo = null;

export function watch(toaster) {
  toaster.addEventListener("focusin", (event) => {
    // Moving between the toast's own buttons keeps the place it was first entered from.
    returnTo = toaster.contains(event.relatedTarget) ? returnTo : event.relatedTarget;
  });

  toaster.addEventListener("focusout", (event) => {
    // Focus went on somewhere else on purpose, so there is nothing to go back to.
    if (event.relatedTarget && !toaster.contains(event.relatedTarget)) {
      returnTo = null;
    }
  });
}

// Called once the toast has gone. Only when focus has fallen to the document: anywhere else it has been put on purpose.
export function restoreFocus() {
  const target = returnTo;
  returnTo = null;
  if (target?.isConnected && (!document.activeElement || document.activeElement === document.body)) {
    target.focus();
  }
}
