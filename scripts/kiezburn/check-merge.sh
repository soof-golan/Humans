#!/usr/bin/env sh
# Kiez Burn fork: the gate before opening an upstream-merge PR. Builds, runs every test project, then runs the
# integration suite, which migrates an empty database through every migration (a fork migration that sorts after an
# upstream rename only fails there). Runs in a long-lived SDK container so NuGet packages and the compiler server
# stay warm between runs; `docker rm -f humans-build` resets it.
set -eu

root=$(git rev-parse --show-toplevel)
name=humans-build

if [ "$(docker inspect -f '{{.State.Running}}' "$name" 2>/dev/null || true)" != "true" ] \
    || [ "$(docker inspect -f '{{range .Mounts}}{{if eq .Destination "/src"}}{{.Source}}{{end}}{{end}}' "$name")" != "$root" ]; then
    docker rm -f "$name" >/dev/null 2>&1 || true
    docker volume create humans-nuget >/dev/null
    docker run -d --name "$name" \
        -v /var/run/docker.sock:/var/run/docker.sock -e TESTCONTAINERS_HOST_OVERRIDE=host.docker.internal \
        -v humans-nuget:/root/.nuget/packages -v "$root":/src -w /src \
        -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 \
        mcr.microsoft.com/dotnet/sdk:10.0 sleep infinity >/dev/null
fi

docker exec "$name" dotnet build Humans.slnx -v quiet
docker exec "$name" dotnet test Humans.slnx -v quiet --no-build
docker exec -e HUMANS_INTEGRATION_TESTS=1 "$name" dotnet test tests/Humans.Integration.Tests -v quiet --no-build
