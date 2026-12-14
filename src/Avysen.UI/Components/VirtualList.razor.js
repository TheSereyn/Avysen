// A list that draws only the rows in view stands in for the rest with an empty spacer above and another below, and
// this works out which rows are in view and how high the spacers are. The Content Security Policy blocks style
// attributes but not styles set by script, so the heights are set here and not in the markup.
//
// The component renders which rows it has drawn (data-first up to data-end) and how many there are (data-count).
// This measures the rows, sizes the spacers to match, and asks the component for more rows as the user scrolls.
//
// Rows differ in height, so a spacer is rarely exactly as high as the rows it replaces. When one changes, this
// scrolls by the difference, so that what the user is looking at stays where it is. A list whose rows are all
// the same height, in a scroller of its own, has no need of that.

const lists = new Map();

// The first row in view, and how far it is down the page.
let anchor = null;
let queued = false;

export function watch(list, component, rowHeight, overscan, holdPlace = true) {
  // The list can be gone by the time this runs, if the user has moved on.
  if (!list?.isConnected) {
    return;
  }

  const state = { list, component, rowHeight, overscan, holdPlace, scroller: scrollParent(list), asked: "", askedAt: 0 };
  if (lists.size === 0) {
    // A scroll doesn't bubble, but it can be heard on its way down to whatever scrolled.
    document.addEventListener("scroll", onScroll, { capture: true, passive: true });
    addEventListener("resize", queueUpdate);
  }

  lists.set(list, state);
  update(state);
  findAnchor();

  state.observer = new MutationObserver(() => {
    update(state);
    if (holdPlace) {
      holdAnchor();
    }
  });
  state.observer.observe(list, { childList: true, attributeFilter: ["data-first", "data-end", "data-count"] });
}

export function unwatch(list) {
  const state = lists.get(list);
  state?.observer?.disconnect();
  lists.delete(list);
  if (lists.size === 0) {
    document.removeEventListener("scroll", onScroll, { capture: true });
    removeEventListener("resize", queueUpdate);
  }
}

function onScroll() {
  findAnchor();
  queueUpdate();
}

// Scrolling makes many events, and one look at where the rows are, each frame, is enough.
function queueUpdate() {
  if (!queued) {
    queued = true;
    requestAnimationFrame(() => {
      queued = false;
      lists.forEach(update);
    });
  }
}

function numbers(list) {
  const { first, end, count } = list.dataset;
  return { first: Number(first), end: Number(end), count: Number(count) };
}

function update(state) {
  const { list, overscan } = state;
  if (!list.isConnected) {
    unwatch(list);
    return;
  }

  const { first, end, count } = numbers(list);
  const above = list.firstElementChild;
  const below = list.lastElementChild;
  // The height of a row is what the drawn ones come to between the spacers, once there are some.
  const drawn = below.getBoundingClientRect().top - above.getBoundingClientRect().bottom;
  if (end > first && drawn > 0) {
    state.rowHeight = drawn / (end - first);
  }

  above.style.height = `${first * state.rowHeight}px`;
  below.style.height = `${(count - end) * state.rowHeight}px`;

  // The rows in view, found from where the list begins now that it is the size it will be.
  const view = state.scroller === document.scrollingElement
    ? { top: 0, bottom: innerHeight }
    : state.scroller.getBoundingClientRect();
  const listTop = above.getBoundingClientRect().top;
  const seenFirst = clamp(Math.floor((view.top - listTop) / state.rowHeight), 0, count);
  const seenEnd = clamp(Math.ceil((view.bottom - listTop) / state.rowHeight), 0, count);

  // Ask only once the rows in view get near the edge of those drawn, so that scrolling a little changes nothing.
  const margin = Math.ceil(overscan / 2);
  const covered = first <= Math.max(0, seenFirst - margin) && end >= Math.min(count, seenEnd + margin);
  if (covered) {
    return;
  }

  const wantFirst = Math.max(0, seenFirst - overscan);
  const wantEnd = Math.min(count, seenEnd + overscan);
  const key = `${wantFirst}:${wantEnd}`;
  // The answer is on its way, unless it was lost.
  if (key === state.asked && performance.now() - state.askedAt < 300) {
    return;
  }

  state.asked = key;
  state.askedAt = performance.now();
  state.component.invokeMethodAsync("Show", wantFirst, wantEnd).catch(() => {
    // The component has gone, with the window or the user's move to another page.
  });
}

function clamp(value, low, high) {
  return Math.min(Math.max(value, low), high);
}

// The nearest ancestor that scrolls, or the page.
function scrollParent(element) {
  for (let parent = element.parentElement; parent; parent = parent.parentElement) {
    if (/auto|scroll/.test(getComputedStyle(parent).overflowY)) {
      return parent;
    }
  }

  return document.scrollingElement;
}

function findAnchor() {
  anchor = null;
  for (const { list, holdPlace } of lists.values()) {
    if (!holdPlace) {
      continue;
    }

    const row = [...list.children].find((child) => !("spacer" in child.dataset) && child.getBoundingClientRect().top >= 0);
    const top = row?.getBoundingClientRect().top;
    if (row && top < innerHeight && (!anchor || top + scrollY < anchor.top)) {
      anchor = { row, top: top + scrollY };
    }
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
