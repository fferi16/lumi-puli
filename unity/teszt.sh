#!/bin/bash
# csak a tesztek, legfeljebb 6 perc; utána a képek egy lapon: TestShots/lap_t.jpg
cd "$(dirname "$0")"; rm -f results.xml
timeout -k 5 360 bash run_unity.sh test.log -buildTarget Android -runTests -testPlatform PlayMode -testResults "$(cygpath -w "$PWD/results.xml")"
[ -f results.xml ] || { echo "HIBA: a teszt nem fejeződött be"; exit 1; }
PYTHONIOENCODING=utf-8 python - <<'E'
import xml.etree.ElementTree as e, glob
from PIL import Image
for c in e.parse('results.xml').iter('test-case'):
    if c.get('result')!='Passed' or 'Keze' in c.get('name'): print(c.get('name'),c.get('result'),(c.findtext('failure/message') or '')[:300],(c.findtext('output') or '')[-120:])
fs=sorted(glob.glob('TestShots/t_*.png'))+sorted(glob.glob('TestShots/k_*.png'))+['TestShots/12_weboldal.png']
s=Image.new('RGB',(2000,1600))
for k,f in enumerate(fs): s.paste(Image.open(f).convert('RGB').crop((90,90,610,610)).resize((400,400)),(400*(k%5),400*(k//5)))
s.save('TestShots/lap_t.jpg'); print(len(fs),"kép")
E
