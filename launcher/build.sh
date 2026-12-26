#!/usr/bin/env bash
# WLOverlay.exe derleme (Linux veya Windows'ta .NET 8 SDK ile)
set -euo pipefail
cd "$(dirname "$0")"
rm -f app.zip
( cd .. && zip -q -X -r launcher/app.zip wl_server.py champions_ocr.py requirements.txt KURULUM.md web/overlay.html web/panel.html )
dotnet build -c Release -nologo -v q
cp bin/Release/net48/WLOverlay.exe ../WLOverlay.exe
echo "OK -> ../WLOverlay.exe"
