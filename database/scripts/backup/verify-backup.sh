#!/usr/bin/env bash
# =====================================================================================================================
# LearningPlatform: backup restore verification (G3)
# =====================================================================================================================
#
# Proves that a pg_dump custom-format archive restores, and (with a manifest) that the restore equals the database it
# was taken from:
#   1. the archive's PGDMP signature and SHA-256 (from the manifest, or given with --sha256), checked on a private
#      copy that is then the one restored;
#   2. a restore into a DISPOSABLE PostgreSQL 18.6 container that this run creates: no network (--network none),
#      data on a size-limited tmpfs, a memory limit, a random one-time password, labelled with this run's id;
#      pg_restore --single-transaction --exit-on-error --no-owner --no-privileges into its own database;
#   3. the restored database's inventory (inventory.sql) compared with the manifest from backup-with-manifest.sh:
#      migration history, schema objects (definition digests), per-table row counts and row digests, sequences;
#   4. an evidence report, REPORT.json (machine-readable) and REPORT.txt (human-readable): counts, digests, object
#      names and outcomes only; never row contents, credentials, token hashes or key material;
#   5. removal of the container it created (and only that one), on every path.
#
# Usage (Git Bash on Windows, or bash on Linux):
#   verify-backup.sh --archive FILE --manifest FILE --report BASE
#   verify-backup.sh --archive FILE --restore-only --sha256 HEX --report BASE   (a backup without a manifest)
#   optional, both: --tmpfs-mib N   size of the restore's in-memory data directory (default 2048, 256..65536)
#                   --memory-mib N  the restore container's memory limit, no swap (default 4096, 512..131072);
#                                   it must exceed --tmpfs-mib by at least 1024 (tmpfs pages count against it)
#   A restore that does not fit fails closed (pg_restore error or the container is killed): result FAIL.
#
# There is no option to name a database or container to restore into: the target is always the container this run
# creates. Existing report files are never overwritten. pg_restore diagnostics are not shown (they can quote data).
# Reports are confidential operational records (object names, counts, digests): keep them with the backups. Every
# file this tool writes is private by default (umask 077: files 0600).
# Exit: 0 PASS (or RESTORED_ONLY with --restore-only), 1 FAIL (including SIGINT, SIGTERM or SIGHUP), 2 usage or refusal.
# =====================================================================================================================
set -euo pipefail
umask 077
export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' LC_ALL=C

readonly IMAGE='postgres:18.6-alpine'
readonly TOOL_LABEL='org.learning-platform.tool=restore-verify'
readonly RESTORE_DB='lp_restore_verify'
readonly TOOL_VERSION='1'
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
usage() {
  echo "usage: $(basename "$0") --archive FILE (--manifest FILE | --restore-only --sha256 HEX) --report BASE [--tmpfs-mib N] [--memory-mib N]" >&2
  exit 2
}

archive='' manifest='' report='' expected_sha='' restore_only=0 tmpfs_mib=2048 memory_mib=4096
while (($#)); do
  case "$1" in
    --archive) archive="${2-}"; shift 2 || usage ;;
    --manifest) manifest="${2-}"; shift 2 || usage ;;
    --report) report="${2-}"; shift 2 || usage ;;
    --sha256) expected_sha="${2-}"; shift 2 || usage ;;
    --restore-only) restore_only=1; shift ;;
    --tmpfs-mib) tmpfs_mib="${2-}"; shift 2 || usage ;;
    --memory-mib) memory_mib="${2-}"; shift 2 || usage ;;
    *) echo "unknown option: $1 (the restore target is always a disposable container created by this tool)" >&2; usage ;;
  esac
done
[[ -n "$archive" && -n "$report" ]] || usage
# Resource limits: plain decimal MiB only (never passed through as Docker options), within fixed bounds, and the
# memory limit leaves at least 1024 MiB for PostgreSQL itself beyond the tmpfs (whose pages count against it).
[[ "$tmpfs_mib" =~ ^[1-9][0-9]{0,5}$ && "$memory_mib" =~ ^[1-9][0-9]{0,5}$ ]] || { echo "--tmpfs-mib and --memory-mib must be whole numbers of MiB" >&2; exit 2; }
((tmpfs_mib >= 256 && tmpfs_mib <= 65536)) || { echo "--tmpfs-mib must be between 256 and 65536" >&2; exit 2; }
((memory_mib >= 512 && memory_mib <= 131072)) || { echo "--memory-mib must be between 512 and 131072" >&2; exit 2; }
((memory_mib >= tmpfs_mib + 1024)) || { echo "--memory-mib must exceed --tmpfs-mib by at least 1024" >&2; exit 2; }
if ((restore_only)); then
  [[ -z "$manifest" && "$expected_sha" =~ ^[0-9a-fA-F]{64}$ ]] || usage
else
  [[ -n "$manifest" && -z "$expected_sha" ]] || usage
  [[ -f "$manifest" ]] || { echo "manifest not found" >&2; exit 2; }
fi
[[ -f "$archive" ]] || { echo "archive not found" >&2; exit 2; }
archive_name="$(basename "$archive")"
[[ "$archive_name" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "archive file name must match [A-Za-z0-9._-]" >&2; exit 2; }
[[ -d "$(dirname "$report")" ]] || { echo "report directory does not exist" >&2; exit 2; }
[[ "$(basename "$report")" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "report name must match [A-Za-z0-9._-]" >&2; exit 2; }
report_json="$report.json" report_txt="$report.txt"

# Claim both report files now (exclusive create), so nothing existing is ever overwritten.
(set -o noclobber; : > "$report_json") 2>/dev/null || { echo "refusing to overwrite existing report: $(basename "$report_json")" >&2; exit 2; }
(set -o noclobber; : > "$report_txt") 2>/dev/null || { rm -f "$report_json"; echo "refusing to overwrite existing report: $(basename "$report_txt")" >&2; exit 2; }

run_id="$(od -An -tx1 -N8 /dev/urandom | tr -d ' \n')"
started="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
work="$(mktemp -d)"
cid=''
run_attempted=0
mismatches=()
declare -A facts=()

own_container() {
  # The container must be the one this run created: our label, our run id, and no network. This identity alone
  # decides whether cleanup may remove it.
  [[ -n "$cid" ]] || return 1
  local seen
  seen="$(docker inspect -f '{{index .Config.Labels "org.learning-platform.run"}}|{{index .Config.Labels "org.learning-platform.tool"}}|{{.HostConfig.NetworkMode}}' "$cid" 2>/dev/null)" || return 1
  [[ "$seen" == "$run_id|restore-verify|none" ]] || return 1
  facts[network]=none   # observed, not assumed
}

limits_applied() {
  # The container has exactly the resource limits this run set: memory, memory+swap (no swap) and the tmpfs size.
  local seen
  seen="$(docker inspect -f '{{.HostConfig.Memory}}|{{.HostConfig.MemorySwap}}|{{index .HostConfig.Tmpfs "/var/lib/postgresql"}}' "$cid" 2>/dev/null)" || return 1
  [[ "$seen" == "$((memory_mib * 1048576))|$((memory_mib * 1048576))|size=${tmpfs_mib}m" ]] || return 1
  facts[limits]="$tmpfs_mib|$memory_mib"
}

cleanup() {
  if [[ -n "${child:-}" ]]; then kill "$child" 2>/dev/null || true; wait "$child" 2>/dev/null || true; fi
  # A container created but not started leaves "docker run" without an id: find it by this run's unique label (a
  # random run id), then remove it only if the identity check passes.
  if [[ -z "$cid" ]] && ((run_attempted)); then
    cid="$(docker ps -aq --no-trunc --filter "label=org.learning-platform.run=$run_id" 2>/dev/null | head -n 1)" || cid=''
  fi
  if [[ -n "$cid" ]]; then
    if own_container; then docker rm -f "$cid" >/dev/null 2>&1 || true; fi
    facts[container_removed]="$(docker inspect "$cid" >/dev/null 2>&1 && echo false || echo true)"
  fi
  rm -rf "$work"
}

# JSON string content: backslash and quote escaped, every control character as \u00XX.
json_str() {
  LC_ALL=C awk 'BEGIN { for (i = 1; i < 32; i++) ctl[sprintf("%c", i)] = sprintf("\\u%04x", i) }
    { out = ""; n = length($0)
      for (i = 1; i <= n; i++) { c = substr($0, i, 1)
        if (c == "\\") out = out "\\\\"; else if (c == "\"") out = out "\\\""; else if (c in ctl) out = out ctl[c]; else out = out c }
      printf "%s%s", (NR > 1 ? "\\u000a" : ""), out }' <<< "$1"
}

# Inventory keys (kind + name) must be unique; prints the duplicated keys of a sorted inventory file.
duplicate_keys() { awk -F'\t' '{ k = $2 " " $3; if (n[k]++ == 1) print k }' "$1"; }

write_report() {
  local result="$1" reason="$2" finished
  finished="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  {
    printf '{\n  "tool": "verify-backup", "toolVersion": %s,\n' "$TOOL_VERSION"
    printf '  "result": "%s", "reason": "%s",\n' "$result" "$(json_str "$reason")"
    printf '  "runId": "%s", "startedUtc": "%s", "finishedUtc": "%s",\n' "$run_id" "$started" "$finished"
    printf '  "mode": "%s", "image": "%s", "network": %s,\n' "$( ((restore_only)) && echo restore-only || echo manifest)" "$IMAGE" \
      "$([[ -n "${facts[network]:-}" ]] && printf '"%s"' "${facts[network]}" || echo null)"
    # The limits requested, and whether the container was observed to have exactly them.
    printf '  "limits": { "tmpfsMiB": %s, "memoryMiB": %s, "observed": %s },\n' "$tmpfs_mib" "$memory_mib" \
      "$([[ "${facts[limits]:-}" == "$tmpfs_mib|$memory_mib" ]] && echo true || echo false)"
    printf '  "archive": { "name": "%s", "sizeBytes": %s, "sha256": "%s", "expectedSha256": "%s", "signature": "%s" },\n' \
      "$archive_name" "${facts[size]:-0}" "${facts[sha]:-}" "${facts[expected]:-}" "${facts[signature]:-unchecked}"
    printf '  "restore": { "exitCode": %s, "containerRemoved": %s },\n' "${facts[restore_exit]:-null}" "${facts[container_removed]:-null}"
    printf '  "restored": { "migrations": %s, "lastMigration": "%s", "tables": %s, "rows": %s, "inventoryLines": %s },\n' \
      "${facts[migrations]:-null}" "$(json_str "${facts[last_migration]:-}")" "${facts[tables]:-null}" "${facts[rows]:-null}" "${facts[lines]:-null}"
    printf '  "mismatchCount": %s,\n  "mismatches": [' "${#mismatches[@]}"
    local i
    for i in "${!mismatches[@]}"; do
      ((i)) && printf ','
      printf '\n    "%s"' "$(json_str "${mismatches[$i]}")"
    done
    printf '\n  ]\n}\n'
  } >| "$report_json"
  {
    echo "LearningPlatform backup verification: $result"
    echo "Reason:        $reason"
    echo "Run:           $run_id ($started .. $finished UTC)"
    echo "Mode:          $( ((restore_only)) && echo 'restore only (no manifest: NOT compared with the source)' || echo 'compared with the backup-time manifest')"
    echo "Archive:       $archive_name, ${facts[size]:-0} bytes, signature ${facts[signature]:-unchecked}"
    echo "SHA-256:       ${facts[sha]:-n/a} (expected ${facts[expected]:-n/a})"
    echo "Limits:        tmpfs ${tmpfs_mib} MiB, memory ${memory_mib} MiB (no swap); observed: $([[ "${facts[limits]:-}" == "$tmpfs_mib|$memory_mib" ]] && echo yes || echo no)"
    echo "Restore:       $IMAGE, network ${facts[network]:-not verified}, exit ${facts[restore_exit]:-n/a}, container removed: ${facts[container_removed]:-n/a}"
    echo "Restored:      ${facts[migrations]:-n/a} migrations (last ${facts[last_migration]:-n/a}), ${facts[tables]:-n/a} tables, ${facts[rows]:-n/a} rows"
    echo "Mismatches:    ${#mismatches[@]}"
    local m; for m in "${mismatches[@]}"; do echo "  $m"; done
  } >| "$report_txt"
}

finish() {
  local rc=$?
  trap - EXIT
  cleanup
  if [[ -z "${result:-}" ]]; then result=FAIL; reason="${reason:-unexpected error (exit $rc)}"; fi
  write_report "$result" "$reason"
  echo "verification $result: $reason (report: $(basename "$report_json"), $(basename "$report_txt"))"
  [[ "$result" == PASS || "$result" == RESTORED_ONLY ]] && exit 0 || exit 1
}
trap finish EXIT
fail() { result=FAIL; reason="$1"; exit 1; }
trap 'fail "interrupted (SIGINT)"' INT
trap 'fail "interrupted (SIGTERM)"' TERM
trap 'fail "interrupted (SIGHUP)"' HUP
# Long docker commands run in the background and are waited for, so a signal is handled at once (a foreground command
# would delay the trap until it ends); cleanup() stops the client and removes the container.
child=''
# "<&0" keeps the caller's stdin: a background job would otherwise read /dev/null.
bg_wait() {
  "$@" <&0 &
  child=$!
  local rc=0
  wait "$child" || rc=$?
  child=''
  return "$rc"
}

# 1. Signature and SHA-256 (before anything is started), on a private copy: the bytes that are checked are the bytes
#    that are restored, even if the original changes meanwhile. The copy lives in this run's temporary directory
#    (private: umask 077 is set at the start).
stable="$work/archive.dump"
cp -- "$archive" "$stable" || fail "the archive could not be copied for verification"
facts[size]="$(wc -c < "$stable" | tr -d ' ')"
if [[ "$(head -c 5 "$stable")" == "PGDMP" ]]; then facts[signature]=ok; else facts[signature]=invalid; fail "the archive has no PGDMP signature"; fi
facts[sha]="$(sha256sum "$stable" | cut -d' ' -f1)"
if ((restore_only)); then
  facts[expected]="$(printf '%s' "$expected_sha" | tr 'A-F' 'a-f')"
else
  facts[expected]="$(awk -F'\t' '$1=="LPMANIFEST" && $2=="archive_sha256" {print $3}' "$manifest")"
  [[ "${facts[expected]}" =~ ^[0-9a-f]{64}$ ]] || fail "the manifest has no archive SHA-256"
  grep -q $'^LPINV\tmeta\tserver_major\t' "$manifest" || fail "the manifest has no inventory"
  grep $'^LPINV\t' "$manifest" | sort > "$work/expected.sorted"
  while IFS= read -r line; do mismatches+=("duplicate key in manifest: $line"); done < <(duplicate_keys "$work/expected.sorted")
  ((${#mismatches[@]} == 0)) || fail "the manifest has duplicate inventory keys"
fi
[[ "${facts[sha]}" == "${facts[expected]}" ]] || fail "SHA-256 mismatch"

# 2. A disposable, network-less PostgreSQL with a one-time password (never written anywhere).
password="$(od -An -tx1 -N24 /dev/urandom | tr -d ' \n')"
run_attempted=1
cid="$(docker run -d --rm --network none --tmpfs "/var/lib/postgresql:size=${tmpfs_mib}m" \
  --memory "${memory_mib}m" --memory-swap "${memory_mib}m" \
  --label "$TOOL_LABEL" --label "org.learning-platform.run=$run_id" --name "lp-restore-verify-$run_id" \
  -e "POSTGRES_PASSWORD=$password" -e "POSTGRES_DB=$RESTORE_DB" "$IMAGE" 2>/dev/null)" || fail "the disposable container could not be started"
unset password
own_container || fail "the started container is not the expected disposable container"
limits_applied || fail "the disposable container does not have the requested resource limits"
ready=0
for _ in $(seq 1 90); do
  if docker exec "$cid" pg_isready -q -h 127.0.0.1 -U postgres -d "$RESTORE_DB" >/dev/null 2>&1; then ready=1; break; fi
  sleep 1
done
((ready)) || fail "the disposable PostgreSQL did not become ready"

own_container || fail "container identity check failed before restore"
restore_rc=0
bg_wait docker exec -i "$cid" pg_restore -U postgres -d "$RESTORE_DB" --no-owner --no-privileges --single-transaction --exit-on-error \
  < "$stable" > /dev/null 2>&1 || restore_rc=$?
facts[restore_exit]=$restore_rc   # recorded only once pg_restore has ended (an interrupted restore reports null)
[[ "${facts[restore_exit]}" == 0 ]] || fail "pg_restore failed (exit ${facts[restore_exit]}); diagnostics withheld"

# 3. Inventory of the restore.
own_container || fail "container identity check failed before the inventory"
bg_wait docker exec -i "$cid" psql -X -q -v ON_ERROR_STOP=1 -U postgres -d "$RESTORE_DB" -f - \
  < "$here/inventory.sql" > "$work/restored.tsv" 2>/dev/null || fail "the inventory of the restore failed"
grep $'^LPINV\t' "$work/restored.tsv" | sort > "$work/restored.sorted"
facts[lines]="$(wc -l < "$work/restored.sorted" | tr -d ' ')"
while IFS= read -r line; do mismatches+=("duplicate key in restore: $line"); done < <(duplicate_keys "$work/restored.sorted")
((${#mismatches[@]} == 0)) || fail "the restore has duplicate inventory keys"
facts[migrations]="$(grep -c $'^LPINV\tmigration\t' "$work/restored.sorted" || true)"
facts[last_migration]="$(awk -F'\t' '$2=="migration" {m=$3} END {print m}' "$work/restored.sorted")"
facts[tables]="$(grep -c $'^LPINV\trows\t' "$work/restored.sorted" || true)"
facts[rows]="$(awk -F'\t' '$2=="rows" {s+=$4} END {print s+0}' "$work/restored.sorted")"

if ((restore_only)); then
  result=RESTORED_ONLY
  reason="restored and inventoried; not compared (no manifest)"
  exit 0
fi

# Compare: key = kind + name (unique on both sides, checked above); a key may be missing in the restore, unexpected
# in it, or have a different value.
awk -F'\t' '
  FNR == NR { k = $2 "\t" $3; want[k] = $0; next }
  { k = $2 "\t" $3; if (!(k in want)) print "unexpected in restore: " $2 " " $3; else if (want[k] != $0) print "different: " $2 " " $3; seen[k] = 1 }
  END { for (k in want) if (!(k in seen)) { split(k, p, "\t"); print "missing in restore: " p[1] " " p[2] } }
' "$work/expected.sorted" "$work/restored.sorted" | sort > "$work/diff"
while IFS= read -r line; do mismatches+=("$line"); done < "$work/diff"
((${#mismatches[@]} == 0)) || fail "the restore differs from the manifest"

result=PASS
reason="restored; migrations, schema objects, row counts and row digests equal the manifest"
exit 0
