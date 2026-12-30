#!/usr/bin/env bash
# Makes the local database again from the examples, for example after a change of the data model.
#
# The new database is made next to the old one and only takes its place when everything worked. The old one is kept as a
# backup, with the time in its name. Users, their sign-ins and tokens are copied from the old one. Anything else that was
# only entered through the API or the web UI is not in the new one.
set -euo pipefail

repository="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
api="$repository/src/Wreq.Api"

# The database the API uses; a relative path starts in the folder of the API, because dotnet run works there.
connection="${ConnectionStrings__Wreq:-Data Source=wreq.db}"
if [[ ! $connection =~ [Dd]ata\ [Ss]ource=([^;]+) ]]; then
  echo "No 'Data Source=<file>' in ConnectionStrings__Wreq: $connection" >&2
  exit 2
fi
database="$(cd "$api" && realpath -m "${BASH_REMATCH[1]}")"
new="${database%.db}-new.db"
backup="${database%.db}-$(date +%Y-%m-%d-%H%M%S).db"

# A running API would go on writing to the old file. (Without /proc, so outside Linux, this finds nothing.)
in_use="$(find /proc/[0-9]*/exe /proc/[0-9]*/fd \( -lname "$api/bin/*" -o -lname "$database" \) 2>/dev/null || true)"
if [[ -n $in_use ]]; then
  echo "The API is running, or another program has $database open. Stop it first." >&2
  exit 1
fi

# SQLite keeps recent changes in <file>-wal until the last connection is closed, so these files belong together.
move() {
  local suffix
  for suffix in "" -wal -shm; do
    if [[ -e $1$suffix ]]; then mv "$1$suffix" "$2$suffix"; fi
  done
}
remove_new() { rm -f "$new" "$new-wal" "$new-shm"; }

failed() {
  remove_new
  echo "Failed. The database was not changed: $database" >&2
}
trap failed ERR

echo "Building..."
dotnet build "$api" --nologo --verbosity quiet

remove_new
for example in wreq wreq-ui; do
  for command in "seed-workflow workflow.yaml" "seed-data seed.yaml"; do
    read -r name file <<< "$command"
    # Without the line that names the database: that is still the temporary file.
    ConnectionStrings__Wreq="Data Source=$new" dotnet run --no-build --no-launch-profile --project "$api" -- \
      "$name" "$repository/examples/$example/$file" | { grep -v '^Database: ' || true; }
  done
done

users='There is no user yet. Add yourself: dotnet run --project src/Wreq.Api -- add-user <email> "<name>"'
if [[ -e $database ]]; then
  users="$(ConnectionStrings__Wreq="Data Source=$new" dotnet run --no-build --no-launch-profile --project "$api" -- copy-users "$database")"
fi

trap - ERR
if [[ -e $database ]]; then
  move "$database" "$backup"
  echo "Old database: $backup"
fi
move "$new" "$database"
echo "New database: $database"
echo "$users"
