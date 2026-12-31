#!/usr/bin/env bash
# Makes the database again from the examples, with the users and tokens of the old one. The old database stays beside the new one.
# For a database in another place: ConnectionStrings__Wreq="Data Source=/path/wreq.db" scripts/reseed.sh
set -euo pipefail

# The folder in which the API runs, so that a relative name means the same file here.
cd "$(dirname "${BASH_SOURCE[0]}")/../src/Wreq.Api"
database=$(realpath "$(sed -nE 's/.*data source=([^;]+).*/\1/Ip' <<< "${ConnectionStrings__Wreq:-Data Source=wreq.db}")")
new="$database.new"

stop_if_in_use() {
  # Not by the files -wal and -shm: they also stay when a program has only looked at the database, or was killed.
  if [[ -e "$database" ]] && fuser "$database" > /dev/null 2>&1; then
    echo "The database $database is in use. Stop wreq first. Nothing was changed." >&2
    exit 1
  fi
}

move() {
  for suffix in "" -wal -shm; do
    if [[ -e "$1$suffix" ]]; then mv "$1$suffix" "$2$suffix"; fi
  done
}

wreq() {
  ConnectionStrings__Wreq="Data Source=$new" dotnet run --no-build --no-launch-profile -- "$@" | sed '/^Database: /d'
}

if ! command -v fuser > /dev/null; then
  echo "Without the program fuser, this cannot see whether wreq is running. Make sure that it is not." >&2
fi

stop_if_in_use
if ! log=$(dotnet build --nologo 2>&1); then
  echo "$log" >&2
  exit 1
fi

# Everything goes into a new file. When something fails, the old database is still there, as it was.
trap 'rm -f "$new" "$new-wal" "$new-shm"' EXIT
rm -f "$new" "$new-wal" "$new-shm"
if [[ -e "$database" ]]; then
  wreq copy-users "$database" || echo "Going on without users." >&2
fi

for project in wreq wreq-ui; do
  wreq seed-workflow "../../examples/$project/workflow.yaml"
  wreq seed-data "../../examples/$project/seed.yaml"
done

stop_if_in_use
if [[ -e "$database" ]]; then
  old="$database.old-$(date +%Y%m%d-%H%M%S)"
  move "$database" "$old"
  echo "The old database is now $old"
fi

move "$new" "$database"
echo "The new database is $database"
