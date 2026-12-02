#!/bin/sh
# Decrypts a copy into a plain PostgreSQL dump, to restore it with pg_restore:
#   thre3ways-restore /backups/thre3ways-20261202-033000.dump.enc /backups/restore.dump
# Needs BACKUP_PASSPHRASE, the same as when it was made.
set -eu
if [ $# -ne 2 ]; then
  echo "usage: thre3ways-restore <copy.dump.enc> <out.dump>" >&2
  exit 2
fi
openssl enc -d -aes-256-cbc -pbkdf2 -iter 600000 -pass env:BACKUP_PASSPHRASE -in "$1" -out "$2"
echo "decrypted into $2; restore with: pg_restore --clean --if-exists --no-owner -d thre3ways $2"
