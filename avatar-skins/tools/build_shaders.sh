#!/usr/bin/env bash
# Build the shader bundle (AssetBundle) with Unity 2021.3. Result: out/avatarskins.shaders
# Editor path via UNITY_EXE, else the Unity Hub default path.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
UNITY_EXE="${UNITY_EXE:-$HOME/Unity/Hub/Editor/2021.3.45f2/Editor/Unity}"
[ -x "$UNITY_EXE" ] || { echo "Unity editor not found: $UNITY_EXE (set UNITY_EXE)"; exit 1; }
mkdir -p "$here/out"
log="$here/out/unity-build.log"
# Unity Hub as Flatpak: the licence lives in the sandbox folder and the editor hangs inside the sandbox, so copy the licence over
flat_lic="$HOME/.var/app/com.unity.UnityHub/config/unity3d/Unity/licenses"
if [ -d "$flat_lic" ] && [ ! -e "$HOME/.config/unity3d/Unity/licenses/UnityEntitlementLicense.xml" ]; then
  mkdir -p "$HOME/.config/unity3d/Unity/licenses" && cp "$flat_lic"/* "$HOME/.config/unity3d/Unity/licenses/"
fi
run=("$UNITY_EXE")
# bee_backend does not exit under newer glibc (stdin watchdog): install a wrapper without --stdin-canary
bee="$(dirname "$UNITY_EXE")/Data/bee_backend"
if [ -f "$bee" ] && [ ! -e "$bee.real" ]; then
  mv "$bee" "$bee.real"
  cat > "$bee" <<'WRAP'
#!/bin/bash
# avatar-skins: start without --stdin-canary and with closed input. Original: bee_backend.real
args=()
for a in "$@"; do [ "$a" = "--stdin-canary" ] || args+=("$a"); done
exec "$(dirname "$0")/bee_backend.real" "${args[@]}" </dev/null
WRAP
  chmod +x "$bee"
fi
# Unity's .NET tools need libssl 1.1 (Arch only has OpenSSL 3). Folder with libssl.so.1.1/libcrypto.so.1.1:
SSL11_DIR="${SSL11_DIR:-$HOME/.local/lib/unity-ssl11}"
[ -e "$SSL11_DIR/libssl.so.1.1" ] && export LD_LIBRARY_PATH="$SSL11_DIR${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
"${run[@]}" -batchmode -nographics -quit -projectPath "$here/unity/AvatarSkinsShaders" \
  -buildTarget Win64 -executeMethod BuildShaderBundle.Build -out "$here/out" -logFile "$log" || {
  grep -E "error|Error|Shader:" "$log" | head -40; exit 1; }
grep -E "Shader-Paket|Shader:" "$log" || true
ls -l "$here/out/avatarskins.shaders"
