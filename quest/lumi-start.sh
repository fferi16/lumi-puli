#!/data/data/com.termux/files/usr/bin/bash
# Lumi agyának indítása a szemüvegen. A Lumi alkalmazás hívja (RUN_COMMAND); ha már fut, nem csinál semmit.
P=/data/data/com.termux/files
export PATH="$P/usr/bin:$PATH"
alive() { curl -fsS -m 2 http://127.0.0.1:8791/health >/dev/null 2>&1; }
alive && exit 0
exec 9>"$P/home/.lumi/zar"; flock -n 9 || exit 0          # egyszerre csak egy indítás
# előtérben marad, így a Termux nem tekinti befejezettnek a munkát
exec proot-distro login ubuntu -- /bin/bash -c 'export HOME=/root LANG=C.UTF-8 PATH=/root/.local/bin:/usr/local/bin:/usr/bin:/bin LUMI_PORT=8791 LUMI_IDLE_EXIT=${LUMI_IDLE_EXIT:-300} PYTHONUNBUFFERED=1; cd /root/lumi && exec venv/bin/python lumi_server.py > /root/lumi/naplo.txt 2>&1'
