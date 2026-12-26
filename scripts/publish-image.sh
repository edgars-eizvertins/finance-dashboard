#!/usr/bin/env bash
# Builds the image for amd64 and arm64 and pushes both to Docker Hub under one version.
#
#   ./scripts/publish-image.sh v0.1.0
#
# Needs docker buildx and a "docker login". No emulation: see the comments in the Dockerfile.
set -euo pipefail

VERSION="${1:-}"
IMAGE="${IMAGE:-eeizvertins/finance-dashboard}"
BUILDER="finance-dashboard"

cd "$(dirname "$0")/.."

if [[ ! "$VERSION" =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ ]]; then
  echo "usage: publish-image.sh <version>, for example v0.1.0" >&2
  exit 1
fi

# A published version must point to one commit, and must never change afterwards.
if [[ -n "$(git status --porcelain)" ]]; then
  echo "error: commit or stash your changes before publishing $VERSION" >&2
  exit 1
fi
if answer="$(docker buildx imagetools inspect "$IMAGE:$VERSION" 2>&1)"; then
  echo "error: $IMAGE:$VERSION is already published; use a new version" >&2
  exit 1
elif [[ "$answer" != *"not found"* ]]; then
  echo "error: could not check whether $IMAGE:$VERSION exists: $answer" >&2
  exit 1
fi

# The default builder cannot make an image for two platforms.
docker buildx inspect "$BUILDER" >/dev/null 2>&1 \
  || docker buildx create --name "$BUILDER" --driver docker-container --bootstrap

docker buildx build \
  --builder "$BUILDER" \
  --platform linux/amd64,linux/arm64 \
  --tag "$IMAGE:$VERSION" \
  --tag "$IMAGE:latest" \
  --label "org.opencontainers.image.source=https://github.com/edgars-eizvertins/finance-dashboard" \
  --label "org.opencontainers.image.version=$VERSION" \
  --label "org.opencontainers.image.revision=$(git rev-parse HEAD)" \
  --push \
  .

docker buildx imagetools inspect "$IMAGE:$VERSION"
