#!/bin/bash
# Fájl másolása a szemüveg Ubuntujába, ellenőrzéssel:  push.sh <helyi> <cél az Ubuntuban>
DEV="${QUEST:-192.168.1.115:5555}"; export MSYS_NO_PATHCONV=1
R=/data/data/com.termux/files/usr/var/lib/proot-distro/containers/ubuntu/rootfs; T=/data/local/tmp/lumi_push
adb -s "$DEV" push "$(cygpath -w "$1")" $T >/dev/null 2>&1
X=$(adb -s "$DEV" shell "cat $T | run-as com.termux sh -c 'mkdir -p $R$(dirname "$2") && cat > $R$2'; rm $T; run-as com.termux md5sum $R$2" | cut -d' ' -f1)
[ "$X" = "$(md5sum < "$1" | cut -d' ' -f1)" ] || { echo "HIBÁS MÁSOLÁS: $2"; exit 1; }
