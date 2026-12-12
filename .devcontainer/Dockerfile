FROM mcr.microsoft.com/devcontainers/dotnet:10.0-noble

# sqlite3 is for inspecting development and test databases. Xvfb and the libraries
# Electron needs let the shell's Playwright smoke test run without a desktop.
RUN apt-get update \
    && export DEBIAN_FRONTEND=noninteractive \
    && apt-get install -y --no-install-recommends sqlite3 \
        xvfb xauth libgtk-3-0t64 libnss3 libasound2t64 libgbm1 \
    && rm -rf /var/lib/apt/lists/*

# The base image can lag behind .NET security releases, and global.json does not roll
# back to an older SDK. Install the SDK that global.json pins (keep the two in step)
# next to the image's own.
RUN curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh \
    && bash /tmp/dotnet-install.sh --version 10.0.405 --install-dir /usr/share/dotnet --no-path \
    && rm /tmp/dotnet-install.sh

# Create the mount points for the named volumes so they start out owned by vscode.
RUN mkdir -p /home/vscode/.claude /home/vscode/.nuget/packages \
    && chown -R vscode:vscode /home/vscode/.claude /home/vscode/.nuget
