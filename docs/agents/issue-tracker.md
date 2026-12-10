# Issue tracker: GitHub

Approved issues and specs for this repo live as GitHub issues. Use the `gh` CLI for all operations on them. Drafts live in `.local/`: read `local-work.md` first.

## This repository

- Issues and comments are public. Follow "Public repository rules" in `AGENTS.md`.
- Each slice is a milestone with a parent issue labelled `slice`, which holds its acceptance scenarios. Put a slice's spec there.
- Units of work are sub-issues of the slice, in its milestone. Use `.github/ISSUE_TEMPLATE/work-item.md`, and start the body with `Part of #<parent>.`
- Report bugs with `.github/ISSUE_TEMPLATE/bug.md`.
- Give each work item one `type:` label and the `area:` labels that apply. Bugs use `bug` in place of a `type:` label.
- Add `needs-decision` when an issue is blocked on the maintainer.
- Do not rename, redefine or delete existing labels.

## Conventions

- **Create an issue**: `gh issue create --title "..." --body "..."`. Use a heredoc for multi-line bodies.
- **Read an issue**: `gh issue view <number> --json number,title,body,labels,comments`.
- **List issues**: `gh issue list --state open --json number,title,body,labels,comments --jq '[.[] | {number, title, body, labels: [.labels[].name], comments: [.comments[].body]}]'` with appropriate `--label` and `--state` filters.
- **Make an issue a sub-issue of a parent**: `gh issue create --parent <parent> ...`, or `gh issue edit <parent> --add-sub-issue <child>` afterwards (`gh` 2.94+). Older `gh`: `gh api --method POST repos/<owner>/<repo>/issues/<parent>/sub_issues -F sub_issue_id=<child-db-id>` (database id, as in **Blocking** below). Without sub-issues, put `Part of #<parent>` at the top of the child body.
- **Blocking**: use GitHub's native issue dependencies. Add one with `gh api --method POST repos/<owner>/<repo>/issues/<child>/dependencies/blocked_by -F issue_id=<blocker-db-id>`, where `<blocker-db-id>` is the blocker's numeric **database id** (`gh api repos/<owner>/<repo>/issues/<n> --jq .id`, _not_ the `#number` or `node_id`). An issue is unblocked when every blocker is closed.
- **Comment on an issue**: `gh issue comment <number> --body "..."`
- **Apply / remove labels**: `gh issue edit <number> --add-label "..."` / `--remove-label "..."`
- **Close**: `gh issue close <number> --comment "..."`

Infer the repo from `git remote -v`; `gh` does this automatically when run inside a clone.

## Pull requests as a triage surface

**PRs as a request surface: no.** _(Set to `yes` if this repo treats external PRs as feature requests; `/triage` reads this flag.)_

When set to `yes`, PRs run through the same labels and states as issues, using the `gh pr` equivalents:

- **Read a PR**: `gh pr view <number> --comments` and `gh pr diff <number>` for the diff.
- **List external PRs for triage**: `gh api --paginate 'repos/{owner}/{repo}/pulls?state=open' --jq '.[] | select(.author_association | IN("OWNER","MEMBER","COLLABORATOR") | not) | {number, title, author: .user.login, author_association, labels: [.labels[].name]}'`.
- **Comment / label / close**: `gh pr comment`, `gh pr edit --add-label`/`--remove-label`, `gh pr close`.

GitHub shares one number space across issues and PRs, so a bare `#42` may be either: resolve with `gh pr view 42` and fall back to `gh issue view 42`.

## When a skill says "publish to the issue tracker"

1. Write the draft in `.local/<topic>/`: a spec as `spec.md`, tickets as `issues/<NN>-<slug>.md`, numbered from `01`.
2. Show the maintainer the titles and what would become public, and ask.
3. Once they approve those items, create the GitHub issues. Apply `ready-for-agent` then, not before.

Comments follow the same rule: show the text and ask before posting.

## When a skill says "fetch the relevant ticket"

Read it as in **Read an issue** above.

## Wayfinding operations

Used by `/wayfinder`. Maps and their tickets are working notes, so they stay in `.local/` and are never GitHub issues.

- **Map**: `.local/<topic>/map.md` (the Notes / Decisions-so-far / Fog body).
- **Child ticket**: `.local/<topic>/issues/<NN>-<slug>.md`, numbered from `01`, with the question in the body. A `Type:` line records the ticket type (`research`/`prototype`/`grilling`/`task`); a `Status:` line records `claimed`/`resolved`.
- **Blocking**: a `Blocked by: NN, NN` line near the top. A ticket is unblocked when every file it lists is `resolved`.
- **Frontier**: scan `.local/<topic>/issues/` for files that are open, unblocked and unclaimed; first by number wins.
- **Claim**: set `Status: claimed` and save before any work.
- **Resolve**: append the answer under an `## Answer` heading, set `Status: resolved`, then append a context pointer (gist + link) to the map's Decisions-so-far.
- **Research**: findings go in `.local/<topic>/research/`, not on a branch.
