"""Vystřihne ledovou příšeru z návrhu polepu vozu KlimaMonster.

python3 pc-cistic/assets/priprav_priseru.py <obrázek polepu 1206 x 2622>
Výsledek se ukládá do assets/zdroj, zbytek původní fotky (vůz, SPZ) se nikam nepřenáší.
"""
import os
import sys
from PIL import Image, ImageChops, ImageDraw, ImageEnhance, ImageFilter

SCALE = 1206 / 920
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'zdroj')


def cut(image, left, top, right, bottom, width):
    part = image.crop([round(v * SCALE) for v in (left, top, right, bottom)])
    part = part.resize((width, round(width * part.height / part.width)), Image.LANCZOS)
    return part.filter(ImageFilter.UnsharpMask(2.2, 70, 2))


def grade(image, contrast, color):
    return ImageEnhance.Color(ImageEnhance.Contrast(image).enhance(contrast)).enhance(color)


def main():
    van = Image.open(sys.argv[1]).convert('RGB')

    # Celá hlava s průhlednými, změkčenými okraji: v záhlaví vystupuje ze tmy jako na voze.
    head = grade(cut(van, 678, 1060, 893, 1297, 400), 1.12, 1.15)
    w, h = head.size
    shape = Image.new('L', head.size, 0)
    ImageDraw.Draw(shape).polygon(
        [(int(x * w), int(y * h)) for x, y in
         [(.15, .17), (.27, .075), (.80, .075), (.89, .17), (.945, .45), (.955, .78), (.80, .89), (.62, .86),
          (.45, .93), (.22, .87), (.10, .82), (.14, .62), (.105, .48), (.12, .34)]],
        fill=255)
    shape = shape.filter(ImageFilter.GaussianBlur(w * .03))
    # Tmavé pozadí mezi rampouchy zprůhlední, aby nebyl vidět lak a spáry vozu.
    light = head.convert('L').point(lambda v: min(255, max(0, (v - 14) * 7)))
    core = Image.new('L', head.size, 0)
    ImageDraw.Draw(core).ellipse((w * .16, h * .14, w * .88, h * .84), fill=255)
    core = core.filter(ImageFilter.GaussianBlur(w * .05))
    head.putalpha(ImageChops.multiply(shape, ImageChops.lighter(light, core)))
    clean = Image.new('RGBA', head.size, (0, 0, 0, 0))
    clean.paste(head, mask=head.getchannel('A').point(lambda v: 255 if v else 0))
    clean.save(os.path.join(OUT, 'hlava.png'), optimize=True)

    # Obličej pro ikonu. Pro malé velikosti jen oči a tlama, jinak by splynuly.
    grade(cut(van, 690, 1066, 880, 1256, 512), 1.15, 1.2).save(os.path.join(OUT, 'oblicej.png'))
    grade(cut(van, 717, 1086, 846, 1215, 512), 1.35, 1.5).save(os.path.join(OUT, 'oblicej-maly.png'))


main()
