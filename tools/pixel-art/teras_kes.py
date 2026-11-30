"""Kafe setini Gemini görsellerinden keser ve temizler.

  ai-src/kafe_teras.png    -> Cafe/kafe_gemini.png (cephe) ve Cafe/Teras prop'ları (kutular aşağıda);
                              masa_sandalye'den sadece ortadaki masa (masa.png) ayrılır
  ai-src/teras_mobilya.png -> Cafe/Teras/teras_mobilya.png ve split_parts ile oyunda kullanılan mobilya

Renkler görselin kendi renkleridir; PALETTE=cozy ortak palete çeker (clean_ai.py).
Kullanım: python3 teras_kes.py [Cafe_klasörü]   (sonra çit için: fence.py)
"""
import os, shutil, subprocess, sys, tempfile
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, 'ai-src', 'kafe_teras.png')
MOBILYA_SRC = os.path.join(HERE, 'ai-src', 'teras_mobilya.png')
OUT = os.path.join(HERE, '..', '..', 'client', 'Assets', 'Art', 'Custom', 'Cafe')
BOXES = dict(masa_sandalye=(12, 445, 202, 556), semsiye_masa=(192, 383, 338, 556), bank=(328, 458, 438, 556),
             saksi_cicek=(443, 463, 552, 556), fener_direk=(558, 383, 642, 556), menu_tahta=(658, 438, 764, 556),
             saksi_agac=(778, 393, 874, 556), cit=(882, 466, 1008, 556))
MASK = {'semsiye_masa': [(192, 455, 200, 556), (329, 455, 338, 556)]}  # sadece o kesitte: komşu sandalye/bank kenarları
# teras_mobilya'nın parçaları, split_parts sırasıyla (sol kenara göre soldan sağa)
MOBILYA = ('bank_on', 'masa_yuvarlak', 'sandalye_on', 'bank_arka', 'sandalye_arka', 'masa_kare',
           'sandalye_yan_sag', 'semsiye', 'sandalye_yan_sol')


def run(script, *args, **env):
    subprocess.run([sys.executable, os.path.join(HERE, script), *args], check=True, env=dict(os.environ, **env))


def clean(src, out, cut_y, scale, **env):
    run('clean_ai.py', src, out, str(cut_y), str(scale), UP='2', **env)


def main(cafe):
    teras = os.path.join(cafe, 'Teras'); os.makedirs(teras, exist_ok=True)
    im = Image.open(SRC).convert('RGB')
    with tempfile.TemporaryDirectory() as tmp:
        # cephe: sheet'in üstü; alttaki şemsiyenin tepesi taştığı için beyaza boyanır.
        # HOLE=0: cephedeki açık renkler delik sayılmasın.
        facade = im.copy(); ImageDraw.Draw(facade).rectangle((192, 388, 338, 558), fill='white')
        f = os.path.join(tmp, 'kafe_src.png'); facade.save(f)
        clean(f, os.path.join(cafe, 'kafe_gemini.png'), 395, 4.26, HOLE='0')

        for n, b in BOXES.items():
            src = im.copy(); d = ImageDraw.Draw(src)
            for r in MASK.get(n, []): d.rectangle(r, fill='white')
            c = src.crop(b); p = Image.new('RGB', (c.width + 20, c.height + 20), 'white'); p.paste(c, (10, 10))
            f = os.path.join(tmp, f'{n}_src.png'); p.save(f)
            clean(f, os.path.join(teras, f'{n}.png'), 9999, 4.26)

        # yan sandalyeler artık teras_mobilya'dan geliyor: bu ayrımdan sadece masa alınır
        shutil.copy(os.path.join(teras, 'masa_sandalye.png'), os.path.join(tmp, 'masa_sandalye.png'))
        run('split_parts.py', os.path.join(tmp, 'masa_sandalye.png'), 'sandalye_sag', 'masa', 'sandalye_sol')
        shutil.copy(os.path.join(tmp, 'masa.png'), os.path.join(teras, 'masa.png'))

    sheet = os.path.join(teras, 'teras_mobilya.png')
    clean(MOBILYA_SRC, sheet, 9999, 8)
    run('split_parts.py', sheet, *MOBILYA)


if __name__ == '__main__':
    main(sys.argv[1] if len(sys.argv) > 1 else OUT)
