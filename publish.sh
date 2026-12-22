#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "$0")"
rid=${1:-linux-x64}
case "$rid" in
    win-x64|linux-x64) ;;
    *) echo "Выберите win-x64 или linux-x64." >&2; exit 2 ;;
esac
if ! command -v dotnet >/dev/null && [[ -x "$HOME/.dotnet/dotnet" ]]; then
    export PATH="$HOME/.dotnet:$PATH"
fi
out="$PWD/artifacts/Kvinta-$rid"
for app in Desktop Cli; do
    dotnet publish "src/Kvinta.$app" -c Release -r "$rid" --self-contained true \
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false \
        -o "$out"
done
cp START.txt "$out/"
cp -R examples licenses "$out/"
cp src/Kvinta.Sound/Samples/README.md "$out/licenses/Instruments.md"
cd "$out/.."
if [[ $rid == win-x64 ]]; then
    test -f "Kvinta-$rid/Kvinta.Desktop.exe"
    test -f "Kvinta-$rid/Kvinta.Cli.exe"
    zip -qr -FS "Kvinta-$rid.zip" "Kvinta-$rid"
else
    test -x "Kvinta-$rid/Kvinta.Desktop"
    test -x "Kvinta-$rid/Kvinta.Cli"
    tar -czf "Kvinta-$rid.tar.gz" "Kvinta-$rid"
fi
printf 'Приложения и архив собраны в %s\n' "$PWD"
