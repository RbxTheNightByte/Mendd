#!/usr/bin/env bash
# Linux/macOS cross-publish helper. Windows users should double-click build.bat.
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
root="$PWD"
fail() { printf '\nERROR: %s\n' "$*" >&2; exit 1; }
command -v dotnet >/dev/null 2>&1 || fail 'Install the .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0'
sdks="$(dotnet --list-sdks)" || fail 'Could not list .NET SDKs. Repair the .NET 8 SDK installation.'
[[ "$sdks" =~ (^|$'\n')8\. ]] || fail 'The .NET 8 SDK is required: https://dotnet.microsoft.com/download/dotnet/8.0 (Windows: winget install Microsoft.DotNet.SDK.8)'
command -v gzip >/dev/null 2>&1 || fail 'Install gzip using your operating system package manager.'
[[ -f src/MendAntivirus/MendAntivirus.csproj && -f src/MendSetup/MendSetup.csproj ]] ||
  fail 'Extract the complete source folder, including both application .csproj files.'
work="$(mktemp -d "${TMPDIR:-/tmp}/mend-build.XXXXXXXX")" ||
  fail 'Could not create a temporary build directory. Check permissions and disk space.'
trap 'rm -rf -- "$work"' EXIT
common=(-c Release -r win-x64 --self-contained true
  -p:EnableWindowsTargeting=true -p:PublishSingleFile=true
  -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true
  -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false
  -p:DebugType=None -p:DebugSymbols=false)
printf '\n=== Mend Antivirus - cross-publish Windows x64 ===\n[1/4] Publishing the application...\n'
dotnet publish src/MendAntivirus/MendAntivirus.csproj "${common[@]}" \
  -o "$work/app"
app="$work/app/MendAntivirus.exe"
[[ -s "$app" ]] || fail 'Application publish did not produce MendAntivirus.exe.'
assert_single_file() {
  local directory="$1" expected="$2" entry extra=0
  # Leaf-name comparison only, matching the Windows alias-safe validator.
  while IFS= read -r -d '' entry; do
    if [[ ! -f "$entry" || -L "$entry" || "${entry##*/}" != "$expected" ]]; then
      printf 'Unexpected publish companion: %q\n' "$entry" >&2
      extra=1
    fi
  done < <(find "$directory" -mindepth 1 -print0)
  [[ "$extra" == 0 ]] || fail 'Companions listed above must be bundled; no dependency was silently omitted.'
}
assert_single_file "$work/app" MendAntivirus.exe
printf '\n[2/4] Compressing and embedding the application...\n'
mkdir -p src/MendSetup/Payload
payload=src/MendSetup/Payload/MendAntivirus.exe.gz
gzip -n -9 -c -- "$app" > "$work/MendAntivirus.exe.gz"
mv -f -- "$work/MendAntivirus.exe.gz" "$payload"
printf '\n[3/4] Publishing the setup...\n'
dotnet publish src/MendSetup/MendSetup.csproj "${common[@]}" \
  -o "$work/setup"
[[ -s "$work/setup/MendAntivirusSetup.exe" ]] ||
  fail 'Setup publish did not produce MendAntivirusSetup.exe.'
assert_single_file "$work/setup" MendAntivirusSetup.exe
printf '\n[4/4] Copying the final installer...\n'
mkdir -p dist
cp -- "$work/setup/MendAntivirusSetup.exe" dist/MendAntivirusSetup.exe
printf '\nBUILD SUCCEEDED\nOutput: %s/dist/MendAntivirusSetup.exe\n' "$root"
printf 'This is a Windows x64 executable. Validate installer/UAC/shortcuts on Windows before distribution.\n'
