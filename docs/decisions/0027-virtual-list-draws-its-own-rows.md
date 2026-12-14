# 0027: VirtualList decides its own rows

- Status: Accepted
- Date: 2026-12-14
- Issue: #232

## Context

`VirtualList` wrapped Blazor's `Virtualize`, which stands in for the rows it hasn't drawn with two spacers sized by a style attribute. The Content Security Policy blocks style attributes, so each one was reported as a violation: in the server-rendered page, where the style was dropped, and again when Blazor set it by script as the list became interactive. A script set the same heights the policy allows ([0019](0019-scripts-beside-components.md)), but the reports stayed, and the end-to-end check had to leave them out, which could hide real ones. `Virtualize` can't be made to draw its spacers without the attribute.

## Decision

- The policy stays as it is: no `unsafe-inline`, no hashes for style attributes. A script still sets the heights, as 0019 decided, but its last consequence, that the console reports each blocked attribute, no longer holds.
- `VirtualList` no longer uses `Virtualize`. It renders the rows from `data-first` up to `data-end` between two empty spacer items, and the number of rows in `data-count`. Nothing in the markup is sized.
- Its script measures the drawn rows, sets the spacers' heights from script, works out which rows are in view from the list's place in its scroller, and asks the component, through JS interop, for another window of rows when the rows in view near the edge of those drawn. Holding the page in place as the spacers change stays in the script.
- The first draw, including the server-rendered one, is the first 50 rows, so they are on screen before the page is interactive. The spacers have no height until the script runs.
- The end-to-end check reports every violation, and no test filters any out.

## Consequences

- The browser console reports no style attribute for a long list, and tests assert it.
- The windowing, which `Virtualize` did, is ours to maintain: a short script and one component, covered by Playwright tests that scroll long lists.
- Rows still need to be much the same height.
- No dependency is added.
