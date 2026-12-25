#!/usr/bin/env bash
# Notarize one signed item with Apple, then staple its ticket to it (#970).
#
#     release/notarize-and-staple.sh <Plantoir.app | image.dmg> <keychain profile>
#
# publish.sh runs this twice: on the app BEFORE the disk image is made from
# it, then on the image. The notary service takes no bare .app, so an app is
# sent inside a ZIP, and the ticket is stapled to the app, not to the ZIP.
# Apple: "Customizing the notarization workflow",
# https://developer.apple.com/documentation/security/customizing-the-notarization-workflow
#
# Exit 1, saying what failed, at the first step that fails. The status is
# READ rather than trusted to notarytool's exit code: a submission can finish
# and still be refused ("Invalid"), and then Apple's log is printed.
set -uo pipefail

ITEM="${1:?usage: notarize-and-staple.sh <Plantoir.app | image.dmg> <keychain profile>}"
KEYCHAIN_PROFILE="${2:?usage: notarize-and-staple.sh <Plantoir.app | image.dmg> <keychain profile>}"
NAME="$(basename "${ITEM}")"

stop() {
  echo "❌ $1"
  exit 1
}

[[ -e "${ITEM}" ]] || stop "Nothing to notarize: ${ITEM} does not exist."

WORK="$(mktemp -d "${TMPDIR:-/tmp}/plantoir-notarize.XXXXXX")" || stop "Could not make a temporary folder to notarize ${NAME}."
trap 'rm -rf "${WORK}"' EXIT

UPLOAD="${ITEM}"
if [[ -d "${ITEM}" ]]; then
  UPLOAD="${WORK}/${NAME%.app}.zip"
  ditto -c -k --keepParent "${ITEM}" "${UPLOAD}" || stop "Could not make the ZIP that carries ${NAME} to Apple."
fi

echo "   - Sending ${NAME} to Apple and waiting for the answer (usually minutes)..."
RESULT="${WORK}/result.json"
submitted=true
xcrun notarytool submit "${UPLOAD}" --keychain-profile "${KEYCHAIN_PROFILE}" --wait --output-format json > "${RESULT}" || submitted=false
SUBMISSION="$(plutil -extract id raw -o - "${RESULT}" 2>/dev/null)" || SUBMISSION=""
STATUS="$(plutil -extract status raw -o - "${RESULT}" 2>/dev/null)" || STATUS=""
echo "   - Notarization id: ${SUBMISSION:-none}, status: ${STATUS:-none}"

if [[ "${submitted}" != true || "${STATUS}" != "Accepted" ]]; then
  cat "${RESULT}"
  if [[ -n "${SUBMISSION}" ]]; then
    echo "   Apple's log:"
    xcrun notarytool log "${SUBMISSION}" --keychain-profile "${KEYCHAIN_PROFILE}" || true
  fi
  stop "Notarization of ${NAME} failed (status: ${STATUS:-no answer})."
fi

xcrun stapler staple "${ITEM}" || stop "${NAME} was notarized, but its ticket could not be stapled to it."
xcrun stapler validate "${ITEM}" || stop "The ticket stapled to ${NAME} does not validate."
echo "✅ ${NAME} notarized and stapled."
