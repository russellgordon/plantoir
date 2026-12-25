#!/usr/bin/env bash
# Refuse a disk image whose Plantoir.app has no notarization ticket of its own (#970).
#
#     release/check-stapled-image.sh <Plantoir-macOS.dmg>
#
# Asked of the app INSIDE the finished image, because that is the copy a
# teacher drags to Applications: a ticket on the image alone leaves that copy
# to be looked up with Apple at its first open, which a Mac with no network
# cannot do. Mounts the image read-only, out of the Finder's sight, and ejects
# it. Exit 1, saying what failed.
set -uo pipefail

IMAGE="${1:?usage: check-stapled-image.sh <image.dmg>}"
MOUNT="$(mktemp -d "${TMPDIR:-/tmp}/plantoir-image.XXXXXX")" || { echo "❌ Could not make a folder to open the disk image in."; exit 1; }

if ! hdiutil attach "${IMAGE}" -readonly -nobrowse -noautoopen -mountpoint "${MOUNT}" -quiet; then
  rmdir "${MOUNT}"
  echo "❌ Could not open ${IMAGE} to check the app inside it."
  exit 1
fi

fault=""
if [[ ! -d "${MOUNT}/Plantoir.app" ]]; then
  fault="There is no Plantoir.app inside ${IMAGE}."
elif ! xcrun stapler validate "${MOUNT}/Plantoir.app"; then
  fault="The Plantoir.app inside ${IMAGE} has no valid notarization ticket stapled to it."
elif ! codesign --verify --deep --strict "${MOUNT}/Plantoir.app"; then
  fault="The signature of the Plantoir.app inside ${IMAGE} does not verify."
fi

# A volume still busy (Spotlight, say) must not fail a good image.
hdiutil detach "${MOUNT}" -quiet || hdiutil detach "${MOUNT}" -force -quiet || echo "⚠️  Could not eject ${MOUNT}; eject it by hand."
rmdir "${MOUNT}" 2>/dev/null || true

if [[ -n "${fault}" ]]; then
  echo "❌ ${fault}"
  exit 1
fi
echo "✅ The app inside the disk image carries its own ticket."
