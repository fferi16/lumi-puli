#!/bin/bash
# Lumi szerverének (újra)telepítése a szemüvegre; az emlékekhez és a kész tárgyakhoz nem nyúl.
cd "$(dirname "$0")"
set -e
# költözés a régi névről: a mappa az emlékekkel és a hangmodellekkel együtt megy
bash tx.sh "pkill -f [r]ocky_server.py; [ -d ~/.rocky ] && [ ! -d ~/.lumi ] && mv ~/.rocky ~/.lumi; true"
bash ub.sh "[ -d /root/rocky ] && [ ! -d /root/lumi ] && mv /root/rocky /root/lumi; rm -f /root/lumi/rocky_server.py; true"
for f in lumi_server claude_agy hang memoria idojaras kepkereso kapcsolat targyak; do bash push.sh ../server/$f.py /root/lumi/$f.py; done
bash tx.sh "mkdir -p ~/.lumi ~/.termux; echo $(base64 -w0 lumi-start.sh) | base64 -d > ~/.lumi/start.sh; chmod 700 ~/.lumi/start.sh; touch ~/.termux/termux.properties; grep -q '^allow-external-apps *= *true' ~/.termux/termux.properties || echo 'allow-external-apps=true' >> ~/.termux/termux.properties; pkill -f [l]umi_server.py || true"
echo "Lumi szervere a szemüvegen van."
