#!/usr/bin/env bash
set -euo pipefail

wit_dir="$1"
repository="$2"
version="$3"
release_version="$4"

sanctioned_version="1.0.0"
sanctioned_wit="sha256:59515d6e2a632a779106f9132be9e1bb1e090aff4507a726cb74e4b467ce3a99"
sanctioned_readme="sha256:f246d8e7a5905c958aed9eef5393241c6fc6576c8175841ba9dc722624dda8e1"

path="${repository#ghcr.io/}"
token="$(curl -fsS "https://ghcr.io/token?scope=repository:$path:pull" | jq -r .token)"
manifest="$(mktemp)"
trap 'rm -f "$manifest"' EXIT
code="$(curl -s -o "$manifest" -w '%{http_code}' -H "Authorization: Bearer $token" \
  -H "Accept: application/vnd.oci.image.manifest.v1+json, application/vnd.oci.image.index.v1+json, application/vnd.docker.distribution.manifest.v2+json, application/vnd.docker.distribution.manifest.list.v2+json" \
  "https://ghcr.io/v2/$path/manifests/$version")"
case "$code" in
  404)
    echo absent
    exit 0
    ;;
  200) ;;
  *)
    echo "::error::ghcr.io answered $code for $repository:$version." >&2
    exit 1
    ;;
esac

kind="$(jq -r '[.mediaType, .artifactType] | join(" ")' "$manifest")"
if [[ "$kind" != "application/vnd.oci.image.manifest.v1+json application/vnd.reeve.plugin.wit.world.v1" ]]; then
  echo "::error::$repository:$version is not a WIT package pushed by this workflow (manifest and artifact type: $kind)." >&2
  exit 1
fi

published_wit="$(jq -r '.layers[] | select(.annotations["org.opencontainers.image.title"] == "reeve-plugin.wit") | .digest' "$manifest")"
published_readme="$(jq -r '.layers[] | select(.annotations["org.opencontainers.image.title"] == "README.md") | .digest' "$manifest")"
expected_wit="sha256:$(sha256sum "$wit_dir/reeve-plugin.wit" | cut -d' ' -f1)"
expected_readme="sha256:$(sha256sum "$wit_dir/README.md" | cut -d' ' -f1)"

layers_exact="$(jq -r '[(.layers | length == 2), (.layers[] | select(.annotations["org.opencontainers.image.title"] == "reeve-plugin.wit") | .mediaType == "application/vnd.reeve.plugin.wit+text"), (.layers[] | select(.annotations["org.opencontainers.image.title"] == "README.md") | .mediaType == "text/markdown")] | all' "$manifest")"

if [[ "$published_wit" == "$expected_wit" && "$published_readme" == "$expected_readme" && "$layers_exact" == "true" ]]; then
  echo identical
  exit 0
fi

if [[ "$version" == "$sanctioned_version" && "$published_wit" == "$sanctioned_wit" && "$published_readme" == "$sanctioned_readme" ]]; then
  if [[ "$release_version" == *-* ]]; then
    echo "::error::The overwrite of $repository:$version runs only in a stable release. Release a stable version first." >&2
    exit 1
  fi
  echo replace
  exit 0
fi

echo "::error::$repository:$version is published with different content than wit/. A change to the WIT package needs a new WIT package version in wit/reeve-plugin.wit." >&2
exit 1
