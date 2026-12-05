FROM mcr.microsoft.com/devcontainers/dotnet:10.0-noble

# sqlite3 is for inspecting development and test databases. Xvfb and the libraries
# Electron needs let the shell's Playwright smoke test run without a desktop.
RUN apt-get update \
    && export DEBIAN_FRONTEND=noninteractive \
    && apt-get install -y --no-install-recommends sqlite3 \
        xvfb xauth libgtk-3-0t64 libnss3 libasound2t64 libgbm1 \
    && rm -rf /var/lib/apt/lists/*

# Create the mount points for the named volumes so they start out owned by vscode.
RUN mkdir -p /home/vscode/.claude /home/vscode/.nuget/packages \
    && chown -R vscode:vscode /home/vscode/.claude /home/vscode/.nuget
