# The base image's SDK can trail Microsoft's security patches, so copy the exact SDK
# that global.json pins from Microsoft's SDK image in its place. When global.json
# changes, update the tag and its multi-architecture digest, from
# skopeo inspect --raw docker://mcr.microsoft.com/dotnet/sdk:<version>-noble | sha256sum
FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS sdk

FROM mcr.microsoft.com/devcontainers/dotnet:10.0-noble

RUN rm -rf /usr/share/dotnet
COPY --from=sdk /usr/share/dotnet /usr/share/dotnet
RUN dotnet --list-sdks | grep -q "^10.0.405 "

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
