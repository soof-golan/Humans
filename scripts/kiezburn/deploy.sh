#!/usr/bin/env sh
# Kiez Burn fork: deploy the merged kiezburn branch to Fly. Fly builds the image while the tests run here, and the
# image is released only when they pass. Run from a clean checkout of origin/kiezburn; needs the .NET 10 SDK and
# flyctl. The GitHub mirror is synced on release because the helper and /Guide read docs from it.
set -eu

app=kiez-humans
cd "$(git rev-parse --show-toplevel)"

git fetch -q origin kiezburn
if [ -n "$(git status --porcelain)" ] || [ "$(git rev-parse HEAD)" != "$(git rev-parse origin/kiezburn)" ]; then
    echo "Check out a clean origin/kiezburn first (git checkout --detach origin/kiezburn)." >&2
    exit 1
fi

sha=$(git rev-parse --short HEAD)
log=$(mktemp -t kiez-build)
echo "Building $sha on Fly (log: $log) while the tests run"
fly deploy -a "$app" --remote-only --build-only --push --image-label "$sha" >"$log" 2>&1 &
build=$!

tests=0
dotnet build Humans.slnx -v quiet && dotnet test Humans.slnx -v quiet --no-build || tests=$?

build_status=0
wait "$build" || build_status=$?
if [ "$tests" -ne 0 ]; then
    echo "Tests failed; $sha built but not released." >&2
    exit 1
fi
if [ "$build_status" -ne 0 ]; then
    tail -20 "$log" >&2
    echo "Image build failed." >&2
    exit 1
fi

git push -q github origin/kiezburn:refs/heads/kiezburn
fly deploy -a "$app" --image "registry.fly.io/$app:$sha" 2>&1 | grep -E 'good state|Error|error:|failed' || true
echo "Released $sha; /health/live $(curl -s -o /dev/null -w '%{http_code}' https://humans.kiezburn.org/health/live)"
