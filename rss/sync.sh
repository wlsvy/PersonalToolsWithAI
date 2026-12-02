#!/usr/bin/env bash
# Manual RSS sync between PCs: pull → merge the other machines' state files into this DB and rewrite this
# machine's (server --sync, works while the server is running) → commit rss/state. Push yourself when you want.
# Run from Git Bash or a Mac shell: ./rss/sync.sh [profile]
# PowerShell: & "C:/Program Files/Git/bin/bash.exe" rss/sync.sh [profile]   (plain `bash` there may be WSL)
# profile: "" = default (state/, server/src/rss.db); a name = state/<name>/ and server/src/rss-<name>.db
set -euo pipefail
cd "$(dirname "$0")"
dir=$(pwd -W 2>/dev/null || pwd) # .NET on Windows needs C:/... rather than Git Bash's /c/...

# Personal single-user server, so the token lives here on purpose (the user's call).
export RSS_TOKEN="${RSS_TOKEN:-a436b6acdc0cf6a2740e85f1c441ca9f}"
export RSS_PROFILE="${1:-}"
export RSS_SYNC_DIR="$dir"
# Same DB a server started with `dotnet run --project server/src` (and the same RSS_PROFILE) uses.
export RSS_DB="${RSS_DB:-$dir/server/src/rss${RSS_PROFILE:+-$RSS_PROFILE}.db}"

git pull --rebase --autostash
# A running server (dotnet run) locks the build output, so reuse the existing build when there is one.
# ponytail: after pulling server code changes, rebuild (stop the server, dotnet build server/src) to sync with the new code.
nb=$([ -f server/src/bin/Debug/net10.0/rss-server.dll ] && echo --no-build || true)
dotnet run --project server/src $nb -- --sync
git add state
git diff --cached --quiet -- state || git commit -m "Sync RSS state${RSS_PROFILE:+ ($RSS_PROFILE)}" -- state
