@echo off
chcp 65001 >nul
cd /d "%~dp0"
where py >nul 2>nul && (set PY=py -3) || (set PY=python)
if not exist ".venv\Scripts\python.exe" (
  echo Ilk kurulum yapiliyor...
  %PY% -m venv .venv || (echo Python bulunamadi. https://www.python.org/downloads/ adresinden kur ve "Add to PATH" kutusunu isaretle. & pause & exit /b 1)
  ".venv\Scripts\python.exe" -m pip install --upgrade pip >nul
)
echo Paketler kontrol ediliyor...
".venv\Scripts\python.exe" -m pip install -q --disable-pip-version-check -r requirements.txt || (pause & exit /b 1)
".venv\Scripts\python.exe" wl_server.py
pause
