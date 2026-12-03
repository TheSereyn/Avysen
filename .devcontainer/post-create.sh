#!/usr/bin/env bash
# Runs once after the Dev Container is created. Each step is skipped until the
# files it needs exist, so this works before and after the solution is added.
set -euo pipefail

cd "$(dirname "$0")/.."

# Named volumes can be created root-owned on some engines; make sure vscode owns them.
for dir in "$HOME/.claude" "$HOME/.nuget/packages"; do
  if [ ! -w "$dir" ]; then
    sudo chown -R "$(id -u):$(id -g)" "$dir"
  fi
done

# Podman's image builder can drop the sticky bit from /tmp while installing
# Dev Container features. Restore the standard mode; tools such as Claude Code
# refuse to create sockets in a /tmp without it.
if [ "$(stat -c %a /tmp)" != "1777" ]; then
  sudo chmod 1777 /tmp
fi

if [ -f .config/dotnet-tools.json ]; then
  dotnet tool restore
fi

if compgen -G "*.slnx" > /dev/null; then
  dotnet restore --locked-mode
fi

for dir in shell editor; do
  if [ -f "$dir/package-lock.json" ]; then
    (cd "$dir" && npm ci)
  fi
done

echo "Dev Container ready:"
echo "  .NET SDK $(dotnet --version)"
echo "  Node.js $(node --version)"
echo "  $(gh --version | head -n 1)"
echo "  Claude Code $(claude --version 2>/dev/null || echo 'not found')"
