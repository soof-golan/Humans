#!/bin/bash
# Kiez Burn fork: Fly gives a machine one volume, and the app writes to two fixed paths. Point both at the
# volume (mounted root-owned at /data), then drop to appuser as the upstream image does.
set -euo pipefail

mkdir -p /data/uploads /data/db-snapshots
chown appuser:appuser /data/uploads /data/db-snapshots

for link in wwwroot/uploads db-snapshots; do
  rm -rf "/app/$link"
  ln -s "/data/$(basename "$link")" "/app/$link"
done

exec setpriv --reuid appuser --regid appuser --init-groups /app/docker-entrypoint.sh
