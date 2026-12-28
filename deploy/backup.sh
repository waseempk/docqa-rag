#!/bin/bash
# Runs in the "backup" container: one copy of the database a day, kept for 7 days.
trap 'exit 0' TERM

while true; do
  # Always the same temporary name, so an interrupted backup is overwritten and never mistaken for a good one.
  if pg_dump -Fc -f /backups/unfinished; then
    file="/backups/docqa-$(date -u +%Y%m%d-%H%M%S).dump"
    mv /backups/unfinished "$file"
    echo "saved $file"
    find /backups -name 'docqa-*.dump' -mtime +6 -delete
    sleep 86400 &
  else
    echo "backup failed, trying again in a minute" >&2
    sleep 60 &
  fi
  wait $!
done
