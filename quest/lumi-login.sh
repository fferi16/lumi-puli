#!/data/data/com.termux/files/usr/bin/bash
export PATH=/data/data/com.termux/files/usr/bin:$PATH
exec proot-distro login ubuntu -- /bin/bash -c 'export HOME=/root LANG=C.UTF-8 PATH=/root/.local/bin:/usr/bin:/bin; claude auth login --claudeai; echo; claude auth status | grep -q "\"loggedIn\": true" && echo "KESZ, Lumi be van jelentkezve." || echo "Meg nem sikerult, probald ujra."'
