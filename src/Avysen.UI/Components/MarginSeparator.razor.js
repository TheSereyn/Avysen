// A resizable margin's width is the page's --margin-resized property, set here because a style attribute is blocked
// by the Content Security Policy but a style set by script is not. Dragging is here too, since it needs the pointer
// captured and follows it faster than a round trip to the server could. The keys and double-click are Blazor's.
//
// The width is kept in pixels at the default text size, and set in rem, so that the margin grows with the text in it: at
// 200% text a 270 px margin would be a title's width of a few characters.

const property = "--margin-resized";
const defaultTextSize = 16;

// How many pixels one at the default text size is now.
function scale() {
  return parseFloat(getComputedStyle(document.documentElement).fontSize) / defaultTextSize;
}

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
    const pixel = scale();
    let width = from;
    separator.setPointerCapture(event.pointerId);
    separator.focus({ preventScroll: true });

    const move = (moved) => {
      width = Math.round(Math.min(maximum, Math.max(minimum, from + (moved.clientX - start) / pixel)));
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
  if (!separator?.isConnected) {
    return;
  }

  separator.closest(".page")?.style.setProperty(property, `${width / defaultTextSize}rem`);
  separator.setAttribute("aria-valuenow", String(width));
}
