FROM mcr.microsoft.com/devcontainers/dotnet:10.0-noble

# The base image's SDK can trail Microsoft's security patches, so install the exact
# SDK that global.json pins in its place. When global.json changes, update the version
# and the sha512 checksums from the "sdks" files in
# https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json
ARG DOTNET_SDK_VERSION=10.0.405
ARG DOTNET_SDK_SHA512_X64=04194d97c08e371b9a91fa0617ad23dc6b228d3f7c776201c01af1433d569f95f3f30c88c6617c3bbc70f54eb8b4c4333a8b02bdb3ec80fb684dce54e2a37da5
ARG DOTNET_SDK_SHA512_ARM64=edd11c67120c01ca567547f5eaf018fbff6dad7f3bf09b2528b81f4e52c99aec931be3a486552578b988937ef3fabf7a097e9d9fdc91473c79503ae3cee8d7bb
RUN set -eu \
    && case "$(dpkg --print-architecture)" in \
        amd64) arch=x64; sha512="$DOTNET_SDK_SHA512_X64" ;; \
        arm64) arch=arm64; sha512="$DOTNET_SDK_SHA512_ARM64" ;; \
        *) echo "Unsupported architecture" >&2; exit 1 ;; \
       esac \
    && curl -fsSL -o /tmp/dotnet-sdk.tar.gz \
        "https://builds.dotnet.microsoft.com/dotnet/Sdk/$DOTNET_SDK_VERSION/dotnet-sdk-$DOTNET_SDK_VERSION-linux-$arch.tar.gz" \
    && echo "$sha512  /tmp/dotnet-sdk.tar.gz" | sha512sum -c - \
    && rm -rf /usr/share/dotnet/* \
    && tar -xzf /tmp/dotnet-sdk.tar.gz -C /usr/share/dotnet \
    && rm /tmp/dotnet-sdk.tar.gz \
    && dotnet --list-sdks | grep -q "^$DOTNET_SDK_VERSION "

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
