#!/bin/bash
# használat: run_unity.sh <napló> <további Unity-kapcsolók…>
P="$(cygpath -w "$(dirname "$(realpath "$0")")")"; L="$P\\$1"; shift
"/c/Program Files/Unity/Hub/Editor/6000.3.30f1/Editor/Unity.exe" -batchmode -projectPath "$P" -logFile "$L" "$@"
echo "exit $?"
