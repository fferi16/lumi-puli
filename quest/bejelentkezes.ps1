# Lumi bejelentkeztetese a Claude-ba a szemuvegen, de a gepen gepelve.
$p = "/data/data/com.termux/files"
adb -s 192.168.1.115:5555 shell -t "run-as com.termux $p/usr/bin/env -i HOME=$p/home PREFIX=$p/usr TMPDIR=$p/usr/tmp LANG=C.UTF-8 TERM=xterm-256color PATH=$p/usr/bin LD_PRELOAD=$p/usr/lib/libtermux-exec.so ANDROID_DATA=/data ANDROID_ROOT=/system $p/usr/bin/bash $p/home/.lumi/login.sh"
