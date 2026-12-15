#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GODOT_BIN="${GODOT_BIN:-/home/antigravity/.local/godot/Godot_v4.3-stable_mono_linux_x86_64/Godot_v4.3-stable_mono_linux.x86_64}"

echo "[1/4] Validando os 6 contratos JSON em schemas/ e os 155 arquivos históricos em data/..."
python3 -c '
import glob, json, os
root = "'"${ROOT_DIR}"'"
schemas = sorted(glob.glob(os.path.join(root, "schemas", "*.json")))
assert len(schemas) == 6, f"Esperados 6 schemas, encontrados {len(schemas)}"
for s in schemas:
    json.load(open(s, encoding="utf-8"))
seasons = sorted(glob.glob(os.path.join(root, "data", "seasons", "*.json")))
calendars = sorted(glob.glob(os.path.join(root, "data", "calendars", "*.json")))
assert len(seasons) == 77, f"Esperadas 77 temporadas, encontradas {len(seasons)}"
assert len(calendars) == 77, f"Esperados 77 calendarios, encontrados {len(calendars)}"
climates = json.load(open(os.path.join(root, "data", "climates.json"), encoding="utf-8"))
tc = climates["total_circuits"]
assert tc >= 75
print(f"OK: {len(schemas)} schemas, {len(seasons)} temporadas, {len(calendars)} calendarios e {tc} perfis climaticos validados.")
'

echo "[2/4] Executando suíte xUnit completa (Codex 39 + Gemini Fases 1-4)..."
dotnet test "${ROOT_DIR}/tests/F1Sim.Tests/F1Sim.Tests.csproj" -c Release

echo "[3/4] Compilando solução completa F1Simulator1950To2026.sln (.NET 8)..."
dotnet build "${ROOT_DIR}/F1Simulator1950To2026.sln" -c Release

if [ -x "${GODOT_BIN}" ]; then
  echo "[4/4] Executando Smoke-Test Headless do cliente Godot 4.3..."
  dotnet build "${ROOT_DIR}/src/F1Sim.GodotClient/F1Sim.GodotClient.csproj"
  "${GODOT_BIN}" --headless --path "${ROOT_DIR}/src/F1Sim.GodotClient" --import
  "${GODOT_BIN}" --headless --path "${ROOT_DIR}/src/F1Sim.GodotClient" -- --smoke-test
else
  echo "[4/4] GODOT_BIN não encontrado em '${GODOT_BIN}'; pulando smoke-test gráfico."
fi
