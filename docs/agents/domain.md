# Domain docs

How the engineering skills should use this repository's domain documentation when exploring the codebase.

## Before exploring, read these

- **`GLOSSARY.md`** at the repository root, if it exists.
- **`docs/product.md`** for scope and **`docs/architecture.md`** for the technical design. Until `GLOSSARY.md` exists, take domain terms from these.
- **`docs/decisions/`**: the decision records that touch the area you're about to work in. When a skill says "ADR" or `docs/adr/`, it means these. Never create `docs/adr/`.

If `GLOSSARY.md` doesn't exist, **proceed silently**. Don't flag its absence or suggest creating it upfront. The `/domain-modeling` skill (reached via `/grill-with-docs` and `/improve-codebase-architecture`) creates it once the maintainer has agreed the first term. Until a term is agreed, keep it in `.local/`.

## File structure

This is a single-context repository:

```
/
├── GLOSSARY.md            ← created when the first term is settled
├── docs/
│   ├── product.md
│   ├── architecture.md
│   └── decisions/
│       ├── 0000-template.md
│       ├── 0001-desktop-process-model.md
│       └── README.md      ← rules and index
└── src/
```

## Writing a decision record

Draft it in `.local/` until the maintainer approves the decision. Then follow `docs/decisions/README.md`: copy `0000-template.md` to the next number, and add the record to the table in that README.

## Use the glossary's vocabulary

When your output names a domain concept (in an issue title, a refactor proposal, a hypothesis, a test name), use the established term. Don't drift to synonyms the glossary explicitly avoids.

If the concept you need isn't there yet, that's a signal: either you're inventing language the project doesn't use (reconsider) or there's a real gap (note it for `/domain-modeling`).

## Flag conflicts with decision records

If your output contradicts an existing decision record, surface it explicitly rather than silently overriding:

> _Contradicts decision 0005 (how dates, times and zones are stored), but worth reopening because…_
