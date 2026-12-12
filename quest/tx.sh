#!/bin/bash
# Parancs futtatása a szemüveg Termuxában a gépről:  tx.sh 'parancs'   (a Termux GitHub-kiadásával megy)
DEV="${QUEST:-192.168.1.115:5555}"
P=/data/data/com.termux/files
B64=$(printf '%s' "$1" | base64 -w0)
MSYS_NO_PATHCONV=1 adb -s "$DEV" shell "echo $B64 | base64 -d | run-as com.termux $P/usr/bin/env -i HOME=$P/home PREFIX=$P/usr TMPDIR=$P/usr/tmp LANG=C.UTF-8 TERM=xterm PATH=$P/usr/bin LD_PRELOAD=$P/usr/lib/libtermux-exec.so ANDROID_DATA=/data ANDROID_ROOT=/system DEBIAN_FRONTEND=noninteractive $P/usr/bin/bash -s"
