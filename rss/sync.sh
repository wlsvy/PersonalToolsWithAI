#!/usr/bin/env bash
# Manual RSS sync between PCs: pull → merge the other machines' state files into this DB and rewrite this
# machine's (server --sync, works while the server is running) → commit rss/state → push.
# Run from Git Bash (Windows) or a Mac shell: ./rss/sync.sh
set -euo pipefail
cd "$(dirname "$0")"
dir=$(pwd -W 2>/dev/null || pwd) # .NET on Windows needs C:/... rather than Git Bash's /c/...

# Personal single-user server, so the token lives here on purpose (the user's call).
export RSS_TOKEN="${RSS_TOKEN:-a436b6acdc0cf6a2740e85f1c441ca9f}"
export RSS_SYNC_DIR="$dir"
export RSS_DB="${RSS_DB:-$dir/server/src/rss.db}" # same DB `dotnet run --project server/src` uses

git pull --rebase --autostash
dotnet run --project server/src -- --sync
git add state
git diff --cached --quiet -- state || git commit -m "Sync RSS state" -- state
git push
