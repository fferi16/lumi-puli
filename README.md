# Lumi 🐶 – mesebeli puli a szobádban (Meta Quest 3 / 3S)

Lumi egy kicsi, fekete, zsinóros bundájú puli, aki kevert valóságban (mixed reality) a **valódi szobádban** él.
Hall, beszél, magától járkál, felmászik a bútorokra, és egy nyelvi modell (Claude) dönti el, mit csináljon.

*Lumi is a small fairy-tale Puli dog living in your real room in mixed reality on Meta Quest 3 / 3S.
She listens, talks (Hungarian), walks around your scanned furniture and is driven by an LLM (Claude).
Hobby project; code comments and speech are in Hungarian.*

![Lumi](docs/lumi.jpg)

## Mit tud

- **Él a szobában:** a szemüveg szobafelmérése (Scene / MRUK) alapján kerüli a bútorokat, felmászik rájuk, mögéjük bújik, és a bútor el is takarja.
- **Beszélgetés magyarul:** beszédfelismerés és felolvasás; a nevére („Lumi”) figyel.
- **Önálló viselkedés:** ha nem szólsz hozzá, magától sétál, nézelődik, nyújtózik, ásít, egy idő után elalszik.
- **Mozgások:** integetés, mutatás, bukfenc, megrázza magát, farkcsóválás, ül, fekszik, pitizik, hempereg, öröm, szomorúság, kíváncsi fejbillentés, tánc, bújócska, alvás.
- **Rámutatás:** kézzel vagy kontrollerrel a padlóra vagy egy bútorra mutatsz, és odamegy.
- **Menü:** etetés, itatás (tállal), parancsok; éhség és szomjúság, ami két indítás között is megmarad.
- **Elővarázsolt tárgyak:** kérésre a nyelvi modell egyszerű testekből tárgyat rak össze (labda, esernyő, hóember…), amit Lumi használ, te pedig kézbe vehetsz.
- **Tablet, fénykép, böngésző:** lefényképezi, amit látsz, megnézi, képet keres, weboldalt nyit.
- **Bunda:** kb. 1700 valódi hálóból készült zsinór, amely járás és ugrás közben leng (árnyalóban számolva, 72 fps a Quest 3S-en).
- **Határoló nélkül:** átlátszó módban nincs rács, több beszkennelt szobában is működik.

![Mozgások](docs/mozgasok.jpg)

| Menü | Itatás |
|---|---|
| ![Menü](docs/menu.png) | ![Itatás](docs/iszik.png) |

## Felépítés

| Mappa | Mi van benne |
|---|---|
| `unity/` | A szemüveges alkalmazás (Unity 6, URP, OpenXR, Meta XR Core SDK + MR Utility Kit). A jelenetet és a prefabot az `Assets/Lumi/Editor/LumiSetup.cs` állítja elő. |
| `blender/` | `build_lumi.py`: a teljes modellt, a csontvázat, a zsinórokat és az animációkat kódból építi fel (Blender 5.x, háttérben futtatva), és FBX-be menti. |
| `server/` | Lumi „agya”: kis Python-szerver (szándékválasztás nyelvi modellel, beszédfelismerés, felolvasás, memória, időjárás, képkeresés). |
| `quest/` | Szkriptek, amelyek a szervert magára a szemüvegre telepítik (Termux + Ubuntu), így számítógép nélkül is fut. |

Az alkalmazásban **nincs API-kulcs**: a nyelvi modellt a szerver éri el, az alkalmazás csak a helyi szerverrel beszél.

## Fordítás

1. Modell: `blender -b --factory-startup --python build_lumi.py` a `blender/` mappában, majd az `out/Lumi.fbx` másolása ide: `unity/Assets/Lumi/Model/Lumi.fbx` (a repóban benne van egy kész példány).
2. Unity 6000.3: a `unity/build_all.sh` lefuttatja a beállítást (`LumiSetup.All`), a PlayMode teszteket, és elkészíti az APK-t.
3. Szerver: `python server/lumi_server.py` a gépen, vagy `quest/telepites.sh` a szemüvegre.

A szkriptek Windows + Git Bash környezetre készültek, az útvonalakat a saját gépedhez kell igazítani.

## Megjegyzés

Hobbi projekt, a Metától és az Anthropictól független. A Meta XR SDK-t a Unity csomagkezelője tölti le, nincs a repóban.

## Licenc

[MIT](LICENSE)
