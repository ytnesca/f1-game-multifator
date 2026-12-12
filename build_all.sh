#!/usr/bin/env bash
set -euo pipefail

# ==============================================================================
# F1 SIMULADOR HISTÓRICO & MODERNO (1950–2026) — SPRINT 5 AUTOMATED BUILD GATE
# Strict Quality Gate:
#   Any failure in Etapa 1B (`dotnet test`: +-2% Vmax, +-3% 300-0m Braking,
#   Porpoising zero false positives, 0-byte GC Heap Allocation @ 240Hz, Offline
#   QR .f1ghost SHA-256 & Vulkan/GLES3 LUT Shader) IMMEDIATELY BLOCKS all builds!
# ==============================================================================

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
GODOT_BIN="${GODOT_BIN:-/home/antigravity/.local/godot/Godot_v4.3-stable_mono_linux_x86_64/Godot_v4.3-stable_mono_linux.x86_64}"

echo "[1/8] Sincronizando perfis JSON (12 Eras IP-Safe + 3 Circuitos 1:1) no bundle Godot..."
mkdir -p "${ROOT_DIR}/src/F1Sim.GodotClient/Data" "${ROOT_DIR}/mods"
cp -r "${ROOT_DIR}/data/"* "${ROOT_DIR}/src/F1Sim.GodotClient/Data/"

echo "[2/8] PORTÃO DE QUALIDADE ETAPA 1B — Executando suíte xUnit (Bloqueante)..."
dotnet test "${ROOT_DIR}/tests/F1Sim.Tests/F1Sim.Tests.csproj" -c Release --logger "console;verbosity=normal"

echo "[3/8] Compilando assemblies .NET 8 e executando Smoke-Test Headless Godot 4.3 (Etapa 2)..."
dotnet build "${ROOT_DIR}/F1Simulator1950To2026.sln" -c Release
dotnet build "${ROOT_DIR}/src/F1Sim.GodotClient/F1Sim.GodotClient.csproj"
"${GODOT_BIN}" --headless --path "${ROOT_DIR}/src/F1Sim.GodotClient" --import
"${GODOT_BIN}" --headless --path "${ROOT_DIR}/src/F1Sim.GodotClient" -- --smoke-test

echo "[4/8] Publicando binários CLI de Telemetria & Benchmark (Linux x64 & Windows x64)..."
rm -rf "${ROOT_DIR}/dist"
mkdir -p "${ROOT_DIR}/dist/pc-linux" "${ROOT_DIR}/dist/pc-windows" "${ROOT_DIR}/dist/android"
dotnet publish "${ROOT_DIR}/src/F1Sim.TelemetryCli/F1Sim.TelemetryCli.csproj" \
  -c Release -r linux-x64 --self-contained false -p:PublishSingleFile=true \
  -o "${ROOT_DIR}/dist/pc-linux/telemetry-cli"
dotnet publish "${ROOT_DIR}/src/F1Sim.TelemetryCli/F1Sim.TelemetryCli.csproj" \
  -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true \
  -o "${ROOT_DIR}/dist/pc-windows/telemetry-cli"
cp -r "${ROOT_DIR}/data" "${ROOT_DIR}/dist/pc-linux/data"
cp -r "${ROOT_DIR}/data" "${ROOT_DIR}/dist/pc-windows/data"
mkdir -p "${ROOT_DIR}/dist/pc-linux/mods" "${ROOT_DIR}/dist/pc-windows/mods"

echo "[5/8] Exportando Executável PC Linux x86_64 (Godot 4.3 .NET 8)..."
"${GODOT_BIN}" --headless --path "${ROOT_DIR}/src/F1Sim.GodotClient" \
  --export-release "Linux Desktop" "${ROOT_DIR}/dist/pc-linux/F1Sim1950To2026.x86_64"
chmod +x "${ROOT_DIR}/dist/pc-linux/F1Sim1950To2026.x86_64"

echo "[6/8] Exportando Executável PC Windows x64 (.exe Godot 4.3 .NET 8)..."
"${GODOT_BIN}" --headless --path "${ROOT_DIR}/src/F1Sim.GodotClient" \
  --export-release "Windows Desktop" "${ROOT_DIR}/dist/pc-windows/F1Sim1950To2026.exe"

echo "[7/8] Exportando e Assinando Aplicativo Mobile Android APK (arm64-v8a, < 350 MB, 100% Offline)..."
mkdir -p "${HOME}/.android"
if [ ! -f "${HOME}/.android/debug.keystore" ]; then
  keytool -keyalg RSA -genkeypair -alias androiddebugkey -keypass android \
    -keystore "${HOME}/.android/debug.keystore" -storepass android \
    -dname "CN=Android Debug,O=Android,C=US" -validity 9999 -deststoretype pkcs12
fi
export GODOT_ANDROID_KEYSTORE_DEBUG_PATH="${HOME}/.android/debug.keystore"
export GODOT_ANDROID_KEYSTORE_DEBUG_USER="androiddebugkey"
export GODOT_ANDROID_KEYSTORE_DEBUG_PASSWORD="android"
export GODOT_ANDROID_KEYSTORE_RELEASE_PATH="${HOME}/.android/debug.keystore"
export GODOT_ANDROID_KEYSTORE_RELEASE_USER="androiddebugkey"
export GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD="android"

"${GODOT_BIN}" --headless --path "${ROOT_DIR}/src/F1Sim.GodotClient" \
  --export-release "Android" "${ROOT_DIR}/dist/android/F1Sim1950To2026.apk"

if [ -x "/opt/android-sdk/build-tools/35.0.0/apksigner" ]; then
  /opt/android-sdk/build-tools/35.0.0/apksigner verify --verbose "${ROOT_DIR}/dist/android/F1Sim1950To2026.apk" | head -n 6
fi

echo "[8/8] Empacotando pacotes distribuíveis (.zip Windows/Linux/Código-Fonte) para distribuição e Google Drive..."
(cd "${ROOT_DIR}/dist/pc-windows" && zip -qr "${ROOT_DIR}/dist/F1Sim1950To2026-Windows-x64.zip" .)
(cd "${ROOT_DIR}/dist/pc-linux" && zip -qr "${ROOT_DIR}/dist/F1Sim1950To2026-Linux-x86_64.zip" .)
(cd "${ROOT_DIR}" && zip -qr "${ROOT_DIR}/dist/F1Sim1950To2026-SourceAndData.zip" \
  F1Simulator1950To2026.sln build_all.sh README.md data src tests \
  -x "*/bin/*" "*/obj/*" "*/.godot/*")

echo "=============================================================================="
echo "TODOS OS TESTES (5/5) E BUILDS MULTIPLATAFORMA CONCLUÍDOS COM SUCESSO!"
ls -lh "${ROOT_DIR}/dist/android/F1Sim1950To2026.apk" \
       "${ROOT_DIR}/dist/F1Sim1950To2026-Windows-x64.zip" \
       "${ROOT_DIR}/dist/F1Sim1950To2026-Linux-x86_64.zip" \
       "${ROOT_DIR}/dist/F1Sim1950To2026-SourceAndData.zip" \
       "${ROOT_DIR}/dist/pc-windows/F1Sim1950To2026.exe" \
       "${ROOT_DIR}/dist/pc-linux/F1Sim1950To2026.x86_64"
echo "=============================================================================="
