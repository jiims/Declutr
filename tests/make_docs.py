"""Makes two folders of dummy documents and good and bad photos, without needing Office. Needs Pillow. Usage: make_docs.py <new folder>"""
import os, random, shutil, sys, zipfile
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter
root = sys.argv[1]; Image.init()
def p(*a):
    f = os.path.join(root, *a); os.makedirs(os.path.dirname(f), exist_ok=True); return f
def pack(f, files):
    with zipfile.ZipFile(f, "w", zipfile.ZIP_DEFLATED) as z:
        for n, t in files.items(): z.writestr(n, '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>' + t)
O = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"; R = "http://schemas.openxmlformats.org/package/2006/relationships"; C = "http://schemas.openxmlformats.org/package/2006/content-types"
def rels(*r): return '<Relationships xmlns="%s">%s</Relationships>' % (R, "".join('<Relationship Id="rId%d" Type="%s/%s" Target="%s"/>' % (n + 1, O, t, x) for n, (t, x) in enumerate(r)))
types = '<Types xmlns="%s"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/></Types>' % C

W = 'xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"'
def para(t, size=22, bold=False, brk=False): return '<w:p>%s<w:r><w:rPr>%s<w:sz w:val="%d"/></w:rPr><w:t>%s</w:t></w:r></w:p>' % ('<w:r><w:br w:type="page"/></w:r>' if brk else "", "<w:b/>" if bold else "", size, t)
words = "The river path is flat for the first hour and then climbs through the woods to the old mill. "
body = "".join(para("Chapter %d" % n, 40, True, n > 1) + "".join(para(words * 5) for k in range(4)) for n in (1, 2, 3))
pack(p("one", "Letters", "walk.docx"), {"[Content_Types].xml": types, "_rels/.rels": rels(("officeDocument", "word/document.xml")), "word/document.xml": '<w:document %s><w:body>%s<w:sectPr><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1440" w:right="1440" w:bottom="1440" w:left="1440"/></w:sectPr></w:body></w:document>' % (W, body)})
shutil.copy2(p("one", "Letters", "walk.docx"), p("two", "Old", "walk copy.docx"))
open(p("one", "Letters", "~$walk.docx"), "wb").write(b"x" * 162)       # what Word leaves while a file is open
open(p("one", "Letters", "damaged.docx"), "wb").write(b"PK\3\4 this was once a document" * 40)

A = 'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:r="%s"' % O
def box(n, x, y, w, h, text, size, col, fill=None): return '<p:sp><p:nvSpPr><p:cNvPr id="%d" name="b%d"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x="%d" y="%d"/><a:ext cx="%d" cy="%d"/></a:xfrm><a:prstGeom prst="rect"><a:avLst/></a:prstGeom>%s</p:spPr><p:txBody><a:bodyPr/><a:p><a:r><a:rPr sz="%d"><a:solidFill><a:srgbClr val="%s"/></a:solidFill></a:rPr><a:t>%s</a:t></a:r></a:p></p:txBody></p:sp>' % (n, n, x, y, w, h, '<a:solidFill><a:srgbClr val="%s"/></a:solidFill>' % fill if fill else "", size, col, text)
def slide(t, s, c): return '<p:sld %s><p:cSld><p:bg><p:bgPr><a:solidFill><a:srgbClr val="%s"/></a:solidFill></p:bgPr></p:bg><p:spTree>%s%s</p:spTree></p:cSld></p:sld>' % (A, c, box(2, 900000, 900000, 10000000, 1500000, t, 5400, "FFFFFF"), box(3, 900000, 3200000, 6000000, 2200000, s, 2800, "222222", "FFE08A"))
pages = [slide("Slide one", "Dummy slides", "3A5A8C"), slide("Slide two", "More of them", "8C3A5A"), slide("Slide three", "The end", "3A8C5A")]
files = {"[Content_Types].xml": types, "_rels/.rels": rels(("officeDocument", "ppt/presentation.xml")), "ppt/_rels/presentation.xml.rels": rels(*[("slide", "slides/slide%d.xml" % (n + 1)) for n in range(3)]), "ppt/presentation.xml": '<p:presentation %s><p:sldIdLst>%s</p:sldIdLst><p:sldSz cx="12192000" cy="6858000"/></p:presentation>' % (A, "".join('<p:sldId id="%d" r:id="rId%d"/>' % (256 + n, n + 1) for n in range(3)))}
for n, s in enumerate(pages): files["ppt/slides/slide%d.xml" % (n + 1)] = s
pack(p("one", "Talks", "talk.pptx"), files)
def sheet(n):
    im = Image.new("RGB", (1240, 1754), "white"); d = ImageDraw.Draw(im); d.text((120, 120), "Page %d" % n, fill="#223355", font_size=90)
    for k in range(34): d.text((120, 300 + k * 38), words.strip(), fill="#333333", font_size=26)
    return im
sheets = [sheet(n) for n in range(1, 13)]; sheets[0].save(p("two", "Papers", "report.pdf"), save_all=True, append_images=sheets[1:], resolution=150)
open(p("two", "Papers", "not really.pdf"), "wb").write(b"hello" * 100)

def scene(seed):
    r = random.Random(seed); im = Image.new("RGB", (1600, 1100), tuple(r.randrange(90, 200) for _ in "rgb")); d = ImageDraw.Draw(im)
    for n in range(260):
        x, y, s = r.randrange(1600), r.randrange(1100), r.randrange(12, 160); (d.ellipse if n % 2 else d.rectangle)((x, y, x + s, y + s), fill=tuple(r.randrange(256) for _ in "rgb"))
    return im
def shot(where, seed, change=lambda im: im): change(scene(seed)).save(p(where, "Photos", "%s.jpg" % names[seed]), quality=88)
names = {1: "good 1", 2: "good 2", 3: "soft background", 4: "shaky", 5: "out of focus 1", 6: "out of focus 2", 7: "pocket", 8: "night"}
def background(im):      # only the middle is sharp, as with a portrait
    soft = im.filter(ImageFilter.GaussianBlur(18)); m = Image.new("L", im.size, 0); ImageDraw.Draw(m).ellipse((550, 250, 1050, 900), fill=255); return Image.composite(im, soft, m)
def shake(im):
    out = im.copy()
    for n in range(1, 40): out = Image.blend(out, im.transform(im.size, Image.AFFINE, (1, 0, n, 0, 1, n * 0.6)), 1 / (n + 1))
    return out
shot("one", 1); shot("one", 3, background); shot("one", 4, shake); shot("one", 5, lambda im: im.filter(ImageFilter.GaussianBlur(14))); shot("one", 7, lambda im: ImageEnhance.Brightness(im).enhance(0.09))
shot("two", 2); shot("two", 6, lambda im: im.filter(ImageFilter.GaussianBlur(20)))
def night(im):
    im = ImageEnhance.Brightness(im).enhance(0.12); d = ImageDraw.Draw(im)
    for n in range(30): x, y = random.Random(n).randrange(1500), random.Random(n + 99).randrange(1000); d.rectangle((x, y, x + 60, y + 50), fill="#ffe9b0")
    return im
shot("two", 8, night); shutil.copy2(p("one", "Photos", "good 1.jpg"), p("two", "Photos", "good 1 again.jpg")); scene(2).resize((1500, 1031)).save(p("one", "Photos", "good 2 smaller.jpg"), quality=80)
