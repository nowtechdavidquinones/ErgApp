#!/bin/sh
# Copies the database once at start and then every day at BACKUP_TIME (the stack's time zone, TZ), encrypted with
# BACKUP_PASSPHRASE, into /backups (the last BACKUP_KEEP_LOCAL) and, when BACKUP_REMOTE is set, to that rclone remote
# (kept BACKUP_KEEP_DAYS days), described by RCLONE_CONFIG_BASE64. Nothing secret is printed.
set -eu

: "${PGHOST:=database}"
: "${PGDATABASE:=thre3ways}"
: "${PGUSER:=thre3ways}"
: "${BACKUP_TIME:=03:30}"
: "${BACKUP_KEEP_LOCAL:=7}"
: "${BACKUP_KEEP_DAYS:=30}"
: "${BACKUP_REMOTE:=}"
: "${BACKUP_DIR:=/backups}"
export PGHOST PGDATABASE PGUSER

# Any rclone remote, written by `rclone config` on a computer and passed whole, in base64, so no file is needed here.
if [ -n "${RCLONE_CONFIG_BASE64:-}" ]; then
  mkdir -p "$HOME/.config/rclone"
  umask 077
  echo "$RCLONE_CONFIG_BASE64" | base64 -d > "$HOME/.config/rclone/rclone.conf"
  umask 022
fi

if [ -n "${PGPASSWORD_FILE:-}" ]; then
  PGPASSWORD="$(cat "$PGPASSWORD_FILE")"
  export PGPASSWORD
fi

BACKUP_PASSPHRASE="${BACKUP_PASSPHRASE:-}"
export BACKUP_PASSPHRASE
if [ "${#BACKUP_PASSPHRASE}" -lt 16 ]; then
  echo "backup: BACKUP_PASSPHRASE must have at least 16 characters; no copy is made without it." >&2
  exit 1
fi

log() { echo "backup $(date '+%Y-%m-%d %H:%M:%S'): $*"; }

copy_once() {
  name="thre3ways-$(date '+%Y%m%d-%H%M%S').dump.enc"
  tmp="$BACKUP_DIR/.${name}.part"
  if ! pg_dump --format=custom --no-owner --no-privileges | openssl enc -aes-256-cbc -salt -pbkdf2 -iter 600000 -pass env:BACKUP_PASSPHRASE -out "$tmp"; then
    rm -f "$tmp"
    log "the copy FAILED (database not reachable?); trying again at the next time."
    return 1
  fi

  mv "$tmp" "$BACKUP_DIR/$name"
  log "copy made: $name ($(wc -c < "$BACKUP_DIR/$name") bytes)"
  ls -1t $BACKUP_DIR/thre3ways-*.dump.enc 2>/dev/null | tail -n +"$((BACKUP_KEEP_LOCAL + 1))" | xargs -r rm -f

  if [ -n "$BACKUP_REMOTE" ]; then
    if rclone copy "$BACKUP_DIR/$name" "$BACKUP_REMOTE" --retries 5 --low-level-retries 10 --stats 0; then
      log "uploaded to the cloud ($BACKUP_REMOTE)."
      rclone delete "$BACKUP_REMOTE" --min-age "${BACKUP_KEEP_DAYS}d" --include "thre3ways-*.dump.enc" --stats 0 || log "could not remove old copies in the cloud."
    else
      log "the upload to the cloud FAILED; the copy stays here and the next one tries again."
      return 1
    fi
  else
    log "BACKUP_REMOTE is empty: the copy stays only on this machine."
  fi
}

seconds_until_next() {
  now=$(date +%s)
  next=$(date -d "$(date +%Y-%m-%d) ${BACKUP_TIME}:00" +%s 2>/dev/null || date -d "${BACKUP_TIME}" +%s)
  if [ "$next" -le "$now" ]; then
    next=$((next + 86400))
  fi
  echo $((next - now))
}

log "started: every day at ${BACKUP_TIME}, ${BACKUP_KEEP_LOCAL} copies here, ${BACKUP_KEEP_DAYS} days in the cloud."
until pg_isready -q; do sleep 5; done
copy_once || true
while true; do
  sleep "$(seconds_until_next)"
  copy_once || true
done
