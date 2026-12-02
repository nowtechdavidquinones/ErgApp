#!/bin/sh
# Copies the database once at start and then every day at BACKUP_TIME (the stack's time zone, TZ), encrypted with
# BACKUP_PASSPHRASE, into /backups (the last BACKUP_KEEP_LOCAL) and to the cloud: the destination a platform admin set
# in the app (asked to the server at BACKUP_CONFIG_URL, on the stack's internal port, with the token in
# BACKUP_TOKEN_FILE) or, when there is none, the rclone remote BACKUP_REMOTE described by RCLONE_CONFIG_BASE64, kept
# BACKUP_KEEP_DAYS days. Each copy is reported back to the server. Nothing secret is printed.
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

# The destination set in the app, as rclone settings in the environment (never on a command line, never evaluated):
# sets REMOTE and KEEP_DAYS, or leaves them as the stack's when the server has none or cannot be reached.
use_app_destination() {
  REMOTE="$BACKUP_REMOTE"
  KEEP_DAYS="$BACKUP_KEEP_DAYS"
  [ -n "${BACKUP_CONFIG_URL:-}" ] && [ -r "${BACKUP_TOKEN_FILE:-/nonexistent}" ] || return 0
  config="$(curl -fsS --max-time 20 -H "X-Backup-Token: $(cat "$BACKUP_TOKEN_FILE")" "$BACKUP_CONFIG_URL" 2>/dev/null)" || { log "the server did not answer; using the stack's destination."; return 0; }
  [ -n "$config" ] || return 0

  destination="$(printf '%s' "$config" | jq -r '.destination')"
  address="$(printf '%s' "$config" | jq -r '.address')"
  user="$(printf '%s' "$config" | jq -r '.user')"
  secret="$(printf '%s' "$config" | jq -r '.secret')"
  folder="$(printf '%s' "$config" | jq -r '.path // ""')"
  region="$(printf '%s' "$config" | jq -r '.region // ""')"
  KEEP_DAYS="$(printf '%s' "$config" | jq -r '.keepDays')"
  case "$destination" in
    webdav)
      export RCLONE_CONFIG_APP_TYPE=webdav RCLONE_CONFIG_APP_VENDOR=other
      export RCLONE_CONFIG_APP_URL="$address" RCLONE_CONFIG_APP_USER="$user"
      RCLONE_CONFIG_APP_PASS="$(rclone obscure "$secret")"; export RCLONE_CONFIG_APP_PASS ;;
    s3)
      export RCLONE_CONFIG_APP_TYPE=s3 RCLONE_CONFIG_APP_PROVIDER=Other
      export RCLONE_CONFIG_APP_ENDPOINT="$address" RCLONE_CONFIG_APP_ACCESS_KEY_ID="$user" RCLONE_CONFIG_APP_SECRET_ACCESS_KEY="$secret"
      [ -n "$region" ] && export RCLONE_CONFIG_APP_REGION="$region" ;;
    sftp)
      export RCLONE_CONFIG_APP_TYPE=sftp RCLONE_CONFIG_APP_USER="$user"
      export RCLONE_CONFIG_APP_HOST="${address%%:*}"
      case "$address" in *:*) export RCLONE_CONFIG_APP_PORT="${address##*:}" ;; esac
      RCLONE_CONFIG_APP_PASS="$(rclone obscure "$secret")"; export RCLONE_CONFIG_APP_PASS ;;
    *) log "unknown destination from the server; using the stack's."; return 0 ;;
  esac
  unset secret
  REMOTE="app:$folder"
}

# Tells the server how the copy went, for the platform admin's screen.
report() {
  [ -n "${BACKUP_CONFIG_URL:-}" ] && [ -r "${BACKUP_TOKEN_FILE:-/nonexistent}" ] || return 0
  body="$(jq -nc --argjson ok "$1" --arg bytes "${2:-}" --arg message "$3" '{succeeded: $ok, bytes: (if $bytes == "" then null else ($bytes | tonumber) end), message: $message}')"
  curl -fsS --max-time 20 -H "X-Backup-Token: $(cat "$BACKUP_TOKEN_FILE")" -H "Content-Type: application/json" -d "$body" "${BACKUP_CONFIG_URL}/report" >/dev/null 2>&1 || true
}

copy_once() {
  name="thre3ways-$(date '+%Y%m%d-%H%M%S').dump.enc"
  tmp="$BACKUP_DIR/.${name}.part"
  if ! pg_dump --format=custom --no-owner --no-privileges | openssl enc -aes-256-cbc -salt -pbkdf2 -iter 600000 -pass env:BACKUP_PASSPHRASE -out "$tmp"; then
    rm -f "$tmp"
    log "the copy FAILED (database not reachable?); trying again at the next time."
    report false "" "The copy of the database failed."
    return 1
  fi

  mv "$tmp" "$BACKUP_DIR/$name"
  log "copy made: $name ($(wc -c < "$BACKUP_DIR/$name") bytes)"
  ls -1t $BACKUP_DIR/thre3ways-*.dump.enc 2>/dev/null | tail -n +"$((BACKUP_KEEP_LOCAL + 1))" | xargs -r rm -f

  bytes="$(wc -c < "$BACKUP_DIR/$name")"
  use_app_destination
  if [ -n "$REMOTE" ]; then
    if rclone copy "$BACKUP_DIR/$name" "$REMOTE" --retries 5 --low-level-retries 10 --stats 0; then
      log "uploaded to the cloud."
      rclone delete "$REMOTE" --min-age "${KEEP_DAYS}d" --include "thre3ways-*.dump.enc" --stats 0 || log "could not remove old copies in the cloud."
      report true "$bytes" "Copied and uploaded: $name"
    else
      log "the upload to the cloud FAILED; the copy stays here and the next one tries again."
      report false "$bytes" "The copy was made but the upload to the cloud failed."
      return 1
    fi
  else
    log "no destination in the cloud: the copy stays only on this machine."
    report true "$bytes" "Copied only on the server: no cloud destination."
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
