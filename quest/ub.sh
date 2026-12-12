#!/bin/bash
# Parancs futtatása a szemüveg Ubuntujában:  ub.sh 'parancs'
B=$(printf '%s' "$1" | base64 -w0)
bash "$(dirname "$0")/tx.sh" "proot-distro login ubuntu -- /bin/bash -c 'export PATH=/root/.local/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin HOME=/root LANG=C.UTF-8 DEBIAN_FRONTEND=noninteractive; echo $B | base64 -d | bash'" </dev/null
