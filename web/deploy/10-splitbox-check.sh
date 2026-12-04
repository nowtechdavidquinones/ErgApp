#!/bin/sh
# Refuses to start without the API's public address, or with one that is not plain https: the panel would be useless,
# and the address also goes into the content security policy.
set -eu
case "${SPLITBOX_API_URL:-}" in
  https://*) ;;
  *) echo "splitbox-web: set SPLITBOX_API_URL to the API's https address, e.g. https://splitbox.tudominio.com" >&2; exit 1 ;;
esac
if ! printf '%s' "$SPLITBOX_API_URL" | grep -Eq '^https://[A-Za-z0-9.-]+(:[0-9]{1,5})?$'; then
  echo "splitbox-web: SPLITBOX_API_URL must be only https://host (no path, no slash at the end)" >&2
  exit 1
fi
