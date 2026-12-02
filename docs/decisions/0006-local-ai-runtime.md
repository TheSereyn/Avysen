# 0006: Local AI through llama-server and Microsoft Agent Framework

- Status: Accepted
- Date: 2026-12-02

## Context

AI helps with capture and organisation in the MVP, runs locally for privacy, and must later support hosted providers, chat and agent features without a rewrite. The app must work fully with AI off.

## Decision

- The host starts llama.cpp's llama-server as a supervised child process on loopback with a random key, on first use, and unloads the model when idle.
- The AI layer uses Microsoft Agent Framework on Microsoft.Extensions.AI, connecting to llama-server's OpenAI-compatible endpoint.
- No model is bundled. Users download or import a GGUF model and accept its licence.
- AI returns typed, schema-constrained proposals. It never writes data; accepted proposals run through the normal application services, are marked in the activity log, and the last accepted batch can be undone.

## Consequences

- A crash in the model process cannot take down the host; the host restarts it or reports the failure.
- llama.cpp builds for each platform ship with the app (CPU and Vulkan on x64, CPU on Windows arm64).
- Agent Framework package versions are pinned exactly while any are prerelease.