FROM mcr.microsoft.com/devcontainers/dotnet:10.0-noble

# sqlite3 is for inspecting development and test databases.
RUN apt-get update \
    && export DEBIAN_FRONTEND=noninteractive \
    && apt-get install -y --no-install-recommends sqlite3 \
    && rm -rf /var/lib/apt/lists/*

# Create the mount points for the named volumes so they start out owned by vscode.
RUN mkdir -p /home/vscode/.claude /home/vscode/.nuget/packages \
    && chown -R vscode:vscode /home/vscode/.claude /home/vscode/.nuget
