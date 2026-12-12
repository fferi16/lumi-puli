#!/bin/bash
# felépítés, tesztek, Quest-alkalmazás; hibánál megáll
cd "$(dirname "$0")"
bash run_unity.sh setup.log -quit -buildTarget Android -executeMethod LumiSetup.All
grep -q LUMI_SETUP_OK setup.log || { grep -hE "error CS|Exception" setup.log | sort -u | head -20; echo "HIBA: felépítés"; exit 1; }
rm -f results.xml
bash run_unity.sh test.log -buildTarget Android -runTests -testPlatform PlayMode -testResults "$(cygpath -w "$PWD/results.xml")"
grep -oE '<test-case [^>]*' results.xml | sed -E 's/.* name="([^"]*)".* result="([^"]*)".*/\2 \1/'
grep -A3 "<message>" results.xml | head -20
grep -qE '<test-run [^>]*failed="0"' results.xml || { echo "HIBA: teszt"; exit 1; }
bash run_unity.sh build.log -quit -buildTarget Android -executeMethod LumiSetup.BuildApk
grep -hE "LUMI_BUILD|error CS|Shader error" build.log | sort -u; ls -la Build/Lumi.apk
