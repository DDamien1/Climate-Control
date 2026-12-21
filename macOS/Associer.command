#!/bin/bash
set -euo pipefail
# This fallback writes ONLY the revocable local pairing code copied from
# Climate Control. It never reads or writes the Sensibo API credential.
ROOT="$HOME/Library/Containers/com.nox.climatecontrol.mac.ClimateWidgetLocal/Data"
if [[ ! -d "$ROOT" ]]; then
  echo "Ajoute d'abord le nouveau widget Climate Control · Local sur ton bureau."
  exit 1
fi
CODE="$(pbpaste)"
if [[ ! "$CODE" =~ ^[A-Za-z0-9+/]{43}=$ ]]; then
  echo "Presse-papiers invalide. Clique Activer / associer dans Climate Control, puis relance ce script."
  exit 1
fi
DIR="$ROOT/Library/Application Support/ClimateControlBridge"
umask 077
mkdir -p "$DIR"
chmod 700 "$DIR"
TMP="$(mktemp "$DIR/.pairing.XXXXXX")"
trap 'rm -f "$TMP"' EXIT
printf '%s' "$CODE" > "$TMP"
chmod 600 "$TMP"
mv -f "$TMP" "$DIR/pairing.code"
echo "Code local associé. Retourne dans Climate Control et actualise le widget si nécessaire."
