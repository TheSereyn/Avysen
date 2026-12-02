# 0004: Shared page library; projects with up to two container levels

- Status: Accepted
- Date: 2026-12-02

## Context

Knowledge must outlive the projects it was written for, and one page may be relevant to several projects. Projects need some structure without becoming a heavyweight hierarchy.

## Decision

- All pages are in one tree. A page may have a context (an Area or a Project) that decides where it is listed and what "this project" means for its embeds. Pages are never owned by projects.
- A project contains up to two optional container levels, each typed Group or Objective, in either order, then Tasks, then optional Subtasks (one level).
- Containers have their own self-referencing table, separate from tasks. The container type is a label only in the MVP.
- Folders, custom fields and custom document types are not part of the MVP.

## Consequences

- Completing or archiving a project never archives or deletes its pages.
- A move that would create a third container level is refused.
- Filters and views can include a container and everything beneath it.