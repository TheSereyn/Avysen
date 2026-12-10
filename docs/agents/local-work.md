# Private work

This repository is public, so thinking stays private until the maintainer decides it is worth doing. These rules override where a skill says to save, commit, push or publish its output.

## Where work goes

- **Session scratchpad**: anything disposable, such as temporary scripts, command output and quick experiments. If the tool has no scratchpad, use `.local/tmp/`.
- **`.local/`**: anything private worth keeping between sessions, in a folder per topic: `.local/<topic>/`. Git ignores it. Never add it with `git add -f`.
- **GitHub and tracked files**: only what the maintainer has approved.

| Skill output | Where it goes |
| --- | --- |
| Research findings | `.local/<topic>/research/` |
| Prototypes | `.local/<topic>/prototype/`. If one must sit in the source tree to run, use a local branch and never push it |
| Wayfinder maps and tickets | `.local/<topic>/` |
| Draft specs and tickets | `.local/<topic>/` |
| Draft glossary terms and decision records | `.local/<topic>/` |
| Rejected ideas | `.local/out-of-scope/`, in place of `.out-of-scope/` |
| Lessons and questionnaires | `.local/<topic>/` |

## Making something public

1. The maintainer approves the specific item. "Let's explore this" is not approval, and approving one item does not approve the next.
2. Write a clean version for the public: the decision, the reason and the acceptance criteria. Leave out the discussion and the options that went nowhere, unless a decision record needs them.
3. Do not copy private notes, quote them, link to them or refer to what they say.

Asking for an issue to be built covers the commits, branch and pull request for that issue. It does not cover new issues, comments or notes.

If an idea came from a public issue and is rejected, give the reason in a short reply there, once the maintainer has approved the text.
