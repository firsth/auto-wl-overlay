#!/usr/bin/env bash
# WLOverlay.exe derleme (Linux veya Windows'ta .NET 8 SDK ile)
set -euo pipefail
cd "$(dirname "$0")"
rm -f app.zip
( cd .. && zip -q -X -r launcher/app.zip wl_server.py champions_ocr.py requirements.txt KURULUM.md web/overlay.html web/panel.html )
VER_ARGS=()
if [[ "${GITHUB_REF:-}" == refs/tags/v* ]]; then VER_ARGS=("-p:Version=${GITHUB_REF_NAME#v}"); fi
dotnet build -c Release -nologo -v q "${VER_ARGS[@]}"
cp bin/Release/net48/WLOverlay.exe ../WLOverlay.exe
echo "OK -> ../WLOverlay.exe"
