// A resizable margin's width is the page's --margin-resized property, set here because a style attribute is blocked
// by the Content Security Policy but a style set by script is not. Dragging is here too, since it needs the pointer
// captured and follows it faster than a round trip to the server could. The keys and double-click are Blazor's.

const property = "--margin-resized";

export function attach(separator, dotNet, minimum, maximum, width) {
  // The separator can be gone by the time this runs, if the user has moved on.
  if (!separator?.isConnected) {
    return;
  }

  show(separator, width);
  separator.addEventListener("pointerdown", (event) => {
    if (event.button !== 0) {
      return;
    }

    const start = event.clientX;
    const from = Number(separator.getAttribute("aria-valuenow"));
    let width = from;
    separator.setPointerCapture(event.pointerId);
    separator.focus({ preventScroll: true });

    const move = (moved) => {
      width = Math.round(Math.min(maximum, Math.max(minimum, from + moved.clientX - start)));
      show(separator, width);
    };
    const stop = () => {
      separator.removeEventListener("pointermove", move);
      separator.removeEventListener("pointerup", stop);
      separator.removeEventListener("pointercancel", stop);
      if (width !== from) {
        dotNet.invokeMethodAsync("Dragged", width);
      }
    };
    separator.addEventListener("pointermove", move);
    separator.addEventListener("pointerup", stop);
    separator.addEventListener("pointercancel", stop);
    // Selecting text while dragging would be a distraction.
    event.preventDefault();
  });
}

export function show(separator, width) {
  separator.closest(".page")?.style.setProperty(property, `${width}px`);
  separator.setAttribute("aria-valuenow", String(width));
}
