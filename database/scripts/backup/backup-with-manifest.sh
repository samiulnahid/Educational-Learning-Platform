#!/usr/bin/env bash
# =====================================================================================================================
# LearningPlatform: backup with a verification manifest (G3)
# =====================================================================================================================
#
# Writes a custom-format pg_dump archive of one database in a PostgreSQL container, plus a manifest of that SAME
# moment: the database's inventory (inventory.sql: migrations, schema digests, per-table row counts and row digests,
# never row contents) taken inside the snapshot pg_dump used (pg_export_snapshot, REPEATABLE READ, READ ONLY). Table
# rows and the migration history are therefore read from the same snapshot as the archive, even while the application
# writes data. Schema definitions are NOT snapshot-isolated: PostgreSQL's pg_get_*def functions read the latest
# committed catalog, and pg_dump's table locks end before the inventory runs. Never run a backup while a migration or
# other DDL can run; a concurrent schema change makes the verification fail (never pass) or the backup fail.
# verify-backup.sh later restores the archive into a disposable container and compares it with the manifest.
#
# Usage (Git Bash on Windows, or bash on Linux):
#   backup-with-manifest.sh --container NAME --out-dir DIR --name BASE [--database DB]
#
#   --container  the PostgreSQL container to back up (it is only read: one read-only transaction, pg_dump)
#   --out-dir    an existing directory for the three output files
#   --name       file base name ([A-Za-z0-9._-]); writes BASE.dump, BASE.manifest.tsv and BASE.dump.sha256
#   --database   the database (default: the container's POSTGRES_DB, else its user name)
#
# It connects with the container's own credentials over its local socket (as the documented manual procedure does):
# no credential passes through this script. Nothing is written inside the container. Existing files are never
# overwritten; on any failure or interruption (SIGINT, SIGTERM, SIGHUP) the partial outputs of THIS run are removed.
# After an interruption the read-only session in the source container ends at its next output or when its statement
# finishes. Exit: 0 success, 1 failure, 2 usage or refusal, 128+n on signal n.
# Every output is private by default (umask 077: files 0600): the archive is a full copy of the database.
# =====================================================================================================================
set -euo pipefail
umask 077
export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' LC_ALL=C

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
usage() { echo "usage: $(basename "$0") --container NAME --out-dir DIR --name BASE [--database DB]" >&2; exit 2; }
fail() { echo "backup FAILED: $*" >&2; exit 1; }

container='' out_dir='' name='' database=''
while (($#)); do
  case "$1" in
    --container) container="${2-}"; shift 2 || usage ;;
    --out-dir) out_dir="${2-}"; shift 2 || usage ;;
    --name) name="${2-}"; shift 2 || usage ;;
    --database) database="${2-}"; shift 2 || usage ;;
    *) echo "unknown option: $1" >&2; usage ;;
  esac
done
[[ -n "$container" && -n "$out_dir" && -n "$name" ]] || usage
[[ "$container" =~ ^[A-Za-z0-9][A-Za-z0-9_.-]*$ ]] || { echo "invalid container name" >&2; exit 2; }
[[ "$name" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "invalid --name (allowed: A-Z a-z 0-9 . _ -)" >&2; exit 2; }
[[ -z "$database" || "$database" =~ ^[A-Za-z_][A-Za-z0-9_]*$ ]] || { echo "invalid database name" >&2; exit 2; }
[[ -d "$out_dir" ]] || { echo "output directory does not exist" >&2; exit 2; }

archive="$out_dir/$name.dump"
manifest="$out_dir/$name.manifest.tsv"
checksum="$out_dir/$name.dump.sha256"
for f in "$archive" "$manifest" "$checksum"; do
  [[ ! -e "$f" ]] || { echo "refusing to overwrite existing file: $(basename "$f")" >&2; exit 2; }
done

work="$(mktemp -d)"
created=()
completed=0
child=''
# Cleanup decides by an explicit completion flag, never by the exit status (an EXIT trap run because of a signal can
# see status 0). Until the last output is finalized, every file this run claimed is removed: on failure, on a refusal
# and on SIGINT, SIGTERM or SIGHUP. Files this run did not create are never in "created".
finish() {
  if [[ -n "$child" ]]; then
    kill "$child" 2>/dev/null || true
    wait "$child" 2>/dev/null || true
  fi
  rm -rf "$work"
  if ((completed != 1)); then
    local f
    for f in "${created[@]}"; do rm -f -- "$f"; done
  fi
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP

# One psql session: export the snapshot, run pg_dump in it (the archive goes to stdout), then take the inventory in
# the same transaction (its lines go to stderr, prefixed LPINV). psql stops on any error; a failed pg_dump is turned
# into an error. Nothing is written in the database (READ ONLY).
{
  cat <<'SQL'
\set ON_ERROR_STOP 1
\set QUIET 1
\o /dev/stderr
SET client_min_messages = warning;
BEGIN ISOLATION LEVEL REPEATABLE READ, READ ONLY;
SELECT pg_catalog.pg_export_snapshot() AS lp_snapshot \gset
\setenv LP_SNAPSHOT :lp_snapshot
\! pg_dump --format=custom --snapshot="$LP_SNAPSHOT"
\if :SHELL_ERROR
DO $$ BEGIN RAISE EXCEPTION 'pg_dump failed'; END $$;
\endif
SQL
  cat "$here/inventory.sql"
  printf '%s\n' 'COMMIT;'
} > "$work/program.sql"

# Create each output exclusively (noclobber) before registering it for cleanup, so a failure never removes a file
# this run did not create.
claim() { (set -o noclobber; : > "$1") 2>/dev/null || { echo "refusing to overwrite existing file: $(basename "$1")" >&2; exit 2; }; created+=("$1"); }
claim "$archive"
# Run in the background and wait for it: a signal then interrupts the wait at once (a foreground command would delay
# the trap until it ends), and finish() stops the client before removing the partial archive.
docker exec -i -e "LP_DB=${database}" "$container" sh -c \
  'PGUSER="${POSTGRES_USER:-postgres}"; PGDATABASE="${LP_DB:-${POSTGRES_DB:-$PGUSER}}"; export PGUSER PGDATABASE; exec psql -X -q -v ON_ERROR_STOP=1 -f -' \
  < "$work/program.sql" >| "$archive" 2> "$work/stderr" &
child=$!
set +e
wait "$child"
rc=$?
set -e
child=''
if ((rc != 0)); then
  # psql and pg_dump diagnostics are not shown: they can quote data. Rerun the documented manual steps for details.
  fail "pg_dump or the inventory failed (exit $rc); nothing was kept"
fi

[[ "$(head -c 5 "$archive")" == "PGDMP" ]] || fail "the archive has no PGDMP signature"
if grep -qv $'^LPINV\t' "$work/stderr"; then
  fail "unexpected diagnostic output; nothing was kept"
fi
grep -q $'^LPINV\tmeta\tserver_major\t' "$work/stderr" || fail "the inventory is incomplete"

hash="$(sha256sum "$archive" | cut -d' ' -f1)"
claim "$checksum"
claim "$manifest"
printf '%s  %s\n' "$hash" "$name.dump" >| "$checksum"
{
  printf 'LPMANIFEST\tformat\t1\n'
  printf 'LPMANIFEST\tarchive\t%s\n' "$name.dump"
  printf 'LPMANIFEST\tarchive_sha256\t%s\n' "$hash"
  printf 'LPMANIFEST\tcreated_utc\t%s\n' "$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  cat "$work/stderr"
} >| "$manifest"
completed=1

echo "backup OK: $name.dump ($(wc -c < "$archive" | tr -d ' ') bytes), sha256 $hash"
echo "manifest: $name.manifest.tsv ($(grep -c $'^LPINV\t' "$manifest") inventory lines)"
