#!/bin/sh
set -eu

CDPATH='' cd -- "$(dirname -- "$0")"

rid=${1-win-x64}
if [ "$#" -gt 1 ] || { [ "$rid" != win-x64 ] && [ "$rid" != win-arm64 ]; }; then
    printf '用法：sh build.sh [win-x64|win-arm64]\n' >&2
    exit 2
fi

export PATH="$PATH:${DOTNET_ROOT:-$HOME/.dotnet}:$PWD/build/.dotnet"
if ! command -v dotnet >/dev/null 2>&1; then
    printf '未找到 dotnet，请安装 .NET 10 SDK 或设置 DOTNET_ROOT。\n' >&2
    exit 1
fi

output="$PWD/build/AutoDeploy/$rid"
# publish 会自动还原依赖、编译并将 MaaCore 和资源打包到单个 EXE。
dotnet publish tools/AutoDeploy/AutoDeploy.csproj -c Release -r "$rid" -o "$output"

if [ ! -s "$output/AutoDeploy.exe" ]; then
    printf '未生成 %s/AutoDeploy.exe\n' "$output" >&2
    exit 1
fi

printf '\nEXE 文件：%s/AutoDeploy.exe\n输出目录：%s\n' "$output" "$output"
