"""Rebuild the bioaugmentation RSIs from layered pixel grids with Python and Pillow."""

import json
from math import cos, sin, tau
from random import Random
from pathlib import Path

from PIL import Image

OUT = Path(__file__).resolve().parents[3] / "Resources/Textures/_WG/BioAugments"
# Monolith steel, cyan glass, violet-black resin, xenonid lime, vascular red, amber.
RAMPS = {
    "0123456789": "151824 212330 373a4b 474a5b 606375 707387 9497ab c5c7d4 dfe0e8 edeff7",
    "ABCDEFG": "143047 24546a 277790 379ca6 68cbc7 a9e0da d2fffa",
    "abcdef": "100a18 241c34 423556 655784 9282ab c9b6db",
    "lmnop": "283604 465e07 93ad20 c7df78 e9f9b5",
    # Stem cell serum, from the glass edge to the lit meniscus.
    "hijkwPQX": "103b36 135944 19764d 239855 40bf64 67db76 99ef98 d3ffc2",
    "qrstuv": "400f32 842043 c43954 ea758b ffab9c ffe6cc",
    # Soot, burnt orange, ember and fresh blood for the two animated effects.
    "HIJKLMNO": "562914 753114 9d3712 b73b0c d44709 f64b06 ff6313 ff962b",
    "RSTUVW": "510618 8c0613 b60a10 df1615 fb3824 ff8361",
    "xyz": "994828 d47f20 ffc765",
}
PAL = {key: tuple(bytes.fromhex(value)) for keys, values in RAMPS.items()
       for key, value in zip(keys, values.split(), strict=True)}


class Cell:
    """Draw named parts in stacking order on a common canvas."""

    def __init__(self, size=(32, 32), palette=PAL):
        self.size = size
        self.palette = palette
        self.layers = {}

    def part(self, name, x, y, art, mirror=False):
        layer = self.layers.setdefault(name, Image.new("RGBA", self.size))
        for j, row in enumerate(art.strip("\n").splitlines()):
            for i, key in enumerate(row):
                if key == ".":
                    continue
                pos = (x - i if mirror else x + i, y + j)
                if not all(0 <= v < bound for v, bound in zip(pos, self.size)):
                    raise ValueError((name, pos))
                layer.putpixel(pos, (*self.palette[key], 255))

    def flatten(self):
        image = Image.new("RGBA", self.size)
        for layer in self.layers.values():
            image.alpha_composite(layer)
        return image


def suppressant():
    cell = Cell()
    cell.part("Needle", 5, 19, """
.....64
....76
...76
..76
.76
76
""")
    cell.part("Ampoule", 8, 11, """
........16
.......17E6
......17GED6
.....17GEEDC6
....17GEEDDCC6
...17GEEDDCCB1
..17GEEDDCCB1
.17GEEDDCCB1
176EEDDCCB1
1466DDCCB1
.1446CCB1
..1146B1
....111
""")
    cell.part("Dose marks", 11, 15, "....B\n.....C\n..B\n...C\nB\n.C")
    cell.part("Sleeve", 14, 7, """
.......16
......1776
.....179976
....17997776
...1799777661
..17997776641
.16797776641
1C467776641
.1C4676641
..1C46641
...1C441
....111
""")
    cell.part("Cross", 18, 10, """
..C
.CCC
CCCCC
.CCC
..C
""")
    cell.part("Safety cap", 20, 5, """
...11
..1zy1
.1zzyy1
16zyyyx1
.16yyx1
..16x1
...11
""")
    return cell


def hands(left):
    positions = ((20, 18, 1), (10, 18, -1), (19, 18, 1), (17, 18, -1)) if left else (
        (10, 18, -1), (20, 18, 1), (13, 18, 1), (11, 18, -1))
    cells = []
    for x, y, direction in positions:
        cell = Cell()
        cell.part("Sleeve", x, y, "y\n.76\n.67\n...6\n....6\n.....4", direction < 0)
        cell.part("Ampoule", x, y + 2, "..E\n..EC\n...C", direction < 0)
        cells.append(cell)
    return cells


def heart():
    cell = Cell()
    cell.part("Arteries", 9, 4, """
......qq...qq
.....qtsq.qtsq
.....qusq.qsrq
..qq.qtsqqtsrq...qq
.qtsqqtsrtsrq...qsq
.qtsrqtstrrq..qqtsq
..qtsrrsrrrqqqtsrq
..qrstrrrrssssrrq
...qrsrrrsrrrqqq
....qrrrrrrrq
""")
    cell.part("Ventricles", 6, 10, """
.......qqqqqqq
.....qqstttssrqq
...qqtuuuuttsssrq
..qtvvuttttssrrsrq
.qtvutttsssrqrsssrq
.qtutssrrrqqrrrtssq
quutssrrqqsstsrrtrq
quttssrqstttssrrsrq
qtsssrqstttssssrrq
qssrrqstttsssssrrq
.qrrqstttsssssrrq
..qqrsttssssrrrq
...qrsssssrrrrq
....qrrsrrrrrq
.....qqrrrqqq
.......qqq
""")
    cell.part("Parasitic vessels", 7, 9, """
..b.......bc
..cb.....bcd
...cb...bcd
....bcbcdcb
.....bdcb..cc
....cdcb.cc..cb
..cdcb.bcb....c
.bcb....bc
.bc......bc
bc........bc
c.........bc
.........bc
........bc
.......bc
""")
    return cell


def muscle():
    cell = Cell()
    cell.part("Tendons", 4, 4, """
..................eede
.................efed
................efed
..............deffed
.............defed
............defed
...........defed
""")
    cell.part("Tendons", 4, 19, """
....defeed
....effed
...effed
..efeed
.efed
efed
ed
""")
    cell.part("Fibers", 6, 7, """
...........qqqqqq
.........qqstutsrq
.......qqsuttssrsq
......qsuutssrrstq
.....qsuutssrsttsq
....qsutssrstttsrq
...qsttsrstuttsrrq
...qtssrstuttsrsrq
..qssrrstuttsrstq
..qsrstuutssrsttq
.qsrstuutssrstsrq
.qrstutssrsstsrq
.qrsttssrsttsrq
.qstssrstttsrq
.qssrstttssrq
..qrsstssrqq
...qrrrqqq
....qqq
""")
    cell.part("Sheath", 7, 9, """
............e
.............de
..............dd
""")
    cell.part("Sheath", 7, 18, "ed\n.de\n..de\n...dde\n.....dd")
    return cell


def dermis():
    cell = Cell()
    for i, plate in enumerate((
        """
........aaaaaa
.....aaadefeeedaa
...aadeeeeeddcccbba
..adfeddcbbbbcccccba
.afedcbbaaaaabbbbccba
aeddbaaadccbaaaaabbcba
adbaaacdeeeedcbcaaabba
abaadeedcccdeddccbbaaa
.adecbbbaaabbbcccccba
.adbbaaa...aaabbccbba
..aaa.........aaaaaa
""",
        """
......aaa
...aaadeedaa
.aadeeddddccbaa
adeeccbbbccccbba
adcbbaaaaabbbcba
.abaa.....aaaba
..a.........aa
""",
        """
...aaaaa
.aaadeddba
.aedddcccba
adcbbbbbbcba
abaacdcbaaba
.aadedcccaa
..adcccbba
...abbbba
....abba
.....aa
""",
    )):
        cell.part(f"Plate {i + 1}", (5, 8, 10)[i], (5, 13, 18)[i], plate)
    cell.part("Keel", 13, 6, """
..f
..e
..d
..c
..a
.onm
..n
..m
..a
.onm
..n
..m
..a
.onm
..n
..m
..a
..d
..c
""")
    return cell


def membrane():
    cell = Cell()
    cell.part("Lids", 4, 8, """
.........aaaaaa
......aaaddeeedaaa
....aadfeeddccdddcaa
...afedccbaaaabbccdda
..aeddbaaa.....aaabcca
.aedba.............abca
adcb................aba
aba..................aa
.aca................aca
..ada..............adb
...acca..........accba
....abccaa....aaccbba
......abbccccccbbba
.........aaaaaa
""")
    cell.part("Sclera", 5, 12, """
......bbbbbbbbbb
....bcdefffeeddcbb
..bcdeeffffeeeddccb
bcdeefffffeeeeeeddcbb
bdeeeeeeeeeeeeddddccb
.bddddddddddddddcccb
..bccdddddddddccccb
....bbccccccccbbb
......bbbbbbbbb
""")
    cell.part("Iris", 11, 12, """
..allllla
.anonalna
anponalonm
aopolaalon
aponlaalon
aonnlaalnm
anmnmalnm
.almnalml
..allall
""")
    cell.part("Glint", 12, 13, "fp\npp\n...p")
    return cell


def mycelium():
    cell = Cell()
    cell.part("Rhizome", 4, 4, """
.........bc.........bc
....d.....bc.......bc
....cb....cd......cd
....dc....de.....cd
.....db...dc...bcd
.....cdb..cb..bcd....de
.bc...cdeccb.bcd....dc
..cdc...cddcbcd...bcd
...bcdeedecdedc.bcd
......bbcdedddcddc
........bcdcdbbcbb
...cdddccbccb...ccdeeed
..cd...bbcddb.....bbbccd
.cd....cdecddb.......dc
bc....cdcb.cdccbd......
....bcdc...bc.bbcdc
...cdd...cdec...bcdc
..cdc....dbcc....bcdc
..db...cd..dcb.....bcd
.cd...cd...cdc
.....cd.....de
....cdc......d
....ed
""")
    cell.part("Nodules", 4, 3, """
........no.........noo
...on..opn........opon
..opon..mm.........mm
...mm
""")
    cell.part("Nodules", 4, 8, "....................no\nno.................opon\nom..................mm")
    cell.part("Nodules", 4, 17, """
on
om
...................on
..................opon
.on................mm
opon
.mm.........on
...no......opon
..opon......mm
...mm
""")
    cell.part("Spore bulb", 11, 10, """
...bbb
..bcdecbb
.befefedcb
beffppeedb
bfpppooocb
bepoonnmb
bdonnmmb
.bdmmlb
..bbbb
""")
    return cell


def surge():
    cell = Cell()
    cell.part("Gland", 4, 5, """
...............bbbb
............bbbdeedb
..........bbdefffedcb
........bbdeffedddccb
......bbdeeedccbbccb
.....bdefedccb...bb
....bdeedccb
...bdeedccb........bb
..bdeedccb.......bbdcb
..bedccbb......bbdeedcb
.bddccb......bbdeffedcb
.bdccb......bdeffeddccb
.bccb......bdefeddcccb
..bb......bdeeddcccb
.........bdeeddcccb
........bdeeddcccb
.......bddddcccb
.......bdddccbb
........bcccbb
.........bbb
""")
    cell.part("Impulse", 8, 3, """
............qqq
...........qzzq
..........qzzxq
.........qzzyq
........qzzyxq
.......qzzyxq
......qzzyyxq
.....qzzyyxq
....qzzyyyxqqqqqqq
...qzzzzzzzzzzzzyq
..qzyyyyyyyyyyyxq
.qzyyyyyyyyyyyxq
qzyyyyyyyyyyyxq
qxxxxxxxyyyyxq
.qqqqqqzyyyxq
......qzyyxq
.....qzyyxq
.....qzyxq
....qzyxq
...qzyxq
...qyxq
..qyxq
.qyxq
.qxq
..q
""")
    return cell


def clot():
    cell = Cell()
    cell.part("Droplet", 6, 3, """
.........qq
........qtsq
........qtsq
.......qutsrq
......qutsrrq
......qusssrq
.....qutsssrqq
....qutsssssrrq
...qutsssssssrrq
..qutttssssssrrrq
..qutttssssssssrq
.qutttsssssssssrrq
.qutttsssssssssrrq
qutttssssssssssrrrq
qutttssssssssssrrrq
qtttsssssssssssrrrq
qtttssssssssssrrrrq
qsttsssssssssrrrrrq
.qssssssssssrrrrrq
.qrssssssssrrrrrrq
..qrrssssrrrrrrrq
...qrrrrrrrrrrrq
....qqrrrrrrrqq
......qqqqqqq
""")
    cell.part("Glint", 9, 13, """
..u
.uv
uv
u
""")
    cell.part("Seal", 15, 15, """
....bbb
...bpppb
...bpnpb
.bbbpnnbbbb
bppppnnnnnmb
bponnnnnnnmb
bmmmmnnmmmmb
.bbbmnnmbbb
...bmnnmb
...bmnnmb
....bbbb
""")
    return cell


def sense():
    cell = Cell()
    cell.part("Receptors", 3, 5, """
....bb.............bb
...bfb.............beb
..bebb.............bdeb
.bedb..bb.......bb..bdeb
.bedb.bfb.......beb.bdeb
bedb.bedb.......bdeb.bdeb
bedb.bdb.........bdb.bdeb
bdcb.bdcb.......bccb.bdcb
bdcb.bcb.........bcb.bdcb
bccb..b...........b..bccb
bccb.................bccb
bccb..b...........b..bccb
bdcb.bcb.........bcb.bdcb
bdcb.bccb.......bccb.bdcb
bdcb.bdb.........bdb.bccb
.bdb.bddb.......bddb.bcb
.bddb.bdb.......bdb.bdcb
..bdb..bb.......bb..bcb
...bdb.............bcb
....bb.............bb
""")
    cell.part("Pulse", 3, 7, """
..........aa
.........aGa
.........aGa
.........aFaa
........aFGFa
........aEaEa..aa
.......aFEaDEaaGa
.......aEaaCEaFGFa
aGGFFFFEa.aCEFECDEEEEEEEa
.aaaaaaa...aEECaCCDDDDDa
...........aECa.aaaaaaa
...........aECa
............aEa
............aDa
............aCa
.............a
""")
    return cell


def gauge():
    """32 x 64. The HUD clips the fluid to rows 10 through 53 and moves its surface."""
    chamber, fluid, surface, glass = (Cell((32, 64)) for _ in range(4))
    chamber.part("Reservoir", 6, 8, "\n".join(["01644444433333333210"] * 48))
    fluid.part("Serum", 8, 10, "\n".join(["hiwPwwkkkkjjjiih"] * 44))
    fluid.part("Refraction", 8, 10, """
..PQPPwwwkkj....
..PQQPPPwwkkj...
..PPQQQPPPwwkk..
...PPQQQQPPPwwk.
....wPPQXQQPPPw.
.....wPPPQQXQPP.
......kwwPPPQQP.
.......kkwwwPPP.
.........jkkwww.
...........jjkk.
.............jj.
""")
    fluid.part("Refraction", 8, 32, """
..............j.
............jkk.
..........jkwww.
........jkwwPPP.
......jkwwPPQQP.
....jkwPPQQXQPw.
...kwPPQXQQPPwk.
..wPPQQQPPwwkj..
..PQQQPPwwkj....
..QPPwwkkj......
..Pwwkkj........
""")
    fluid.part("Bubbles", 12, 12, """
......Q
.....X.P
......w
..........
..........
..........
..........
..........
..........
..........
..Q
.X.P
..w
..........
..........
.......Q
..........
..........
..........
....XQ
....Pw
..........
..........
.Q
..........
..........
..........
..........
..........
..........
..........
..........
..........
.......Q
......X.P
.......w
..........
...P
""")
    surface.part("Meniscus", 8, 0, """
...wPQXXGGXQP...
.PQXPPPwwwPQQXQw
XGQwwkkkkkkwwPQX
.QPwwwwwwwwkkjj.
...jkkwwPPwwk...
""")
    glass.part("Walls", 5, 8, "\n".join(["0165..............3210"] * 48))
    glass.part("Reflection", 9, 11, "\n".join(["F"] * 8 + ["E"] * 6 + ["D"] * 4))
    glass.part("Reflection", 9, 33, "D\nE\nE")
    glass.part("Reflection", 9, 39, "\n".join(["D"] * 11))
    for i in range(9):
        glass.part("Scale", 19 if i % 2 == 0 else 21, 12 + i * 5, "7777" if i % 2 == 0 else "66")
    glass.part("Cap", 3, 0, """
.......000000000000
....000667777777666000
..0067799999999977766400
.067766444444444466776640
.076444666777776664446640
01677666666666666666664410
06466777777777777776644410
04446666666666666664444110
01144444444444444444411110
.001111111111111111111100
....000000000000000000
""")
    glass.part("Socket", 3, 53, """
..000................000
.041100000000000000001140
06444111111111111111144410
06776666666666666666664410
04667777777777777776664410
01446666666666666664441110
.014444444444444444411110
..0011111111111111111100
.....0000000000000000
""")
    glass.part("Indicator", 11, 57, """
.00000000.
0177777710
0166666610
.00000000.
""")
    return {"chamber": chamber, "liquid": fluid, "surface": surface, "glass": glass}


def goo():
    return droplet(PAL)


def ichor():
    # Keep the banked chemicals' silhouette, with the reagent's gold under a pale sheen.
    colors = "100a18 f6b933 d47f20 ffd45a ffe789 fff1a6 ffa229 ffc765 ffe579 fff2b0 ffffe6"
    return droplet({key: tuple(bytes.fromhex(value))
                    for key, value in zip("abcdefCDEFG", colors.split(), strict=True)})


def droplet(palette):
    cell = Cell(palette=palette)
    cell.part("resin", 6, 2, """
..........aa
.........aeda
.........adca
........aecbba
........adcbba
.......adccbbba
......addcbbbbba
.....aeddcbbbbbba
....afedccbbbbbbba
...afeddcbbbbbbbbba
..afeddccbbbbbbbbba
..aedccbbbbbbbbbbbca
.adcbbbbbbbbbbbbbbcca
.adcbbbbbbbbbbbbbbcca
adccbbbbbbbbbbbbbbbcca
adcbbbbbbbbbbbbbbbbcca
acbbbbbbbbbbbbbbbbbcda
acbbbbbbbbbbbbbbbbbcda
acbbbbbbbbbbbbbbbbbcca
.accbbbbbbbbbbbbbbcda
.accbbbbbbbbbbbbbcdda
..accbbbbbbbbbbbccda
...acccbbbbbbbccdda
....accccccccdddea
.....aadddddddeaa
.......aaaaaaaa
""")
    cell.part("sheen", 7, 5, """
.........F
........E
.......E
......D
.....D
....E
...EF
..EGG
..GF..DE
.EG..D
.FE.D......cc
.FED.....cd
.ED.....c........c
.D...............D
................DE
...............DE
..c...........DE
...d........CDE
....ed....CDE
......feee
""")
    return cell


def spines():
    cell = Cell()
    for x, y in ((4, 5), (10, 3), (15, 7)):
        cell.part("barbs", x, y, """
...........a
.........afb
.......aafb
......afeeb
.....afedea
....afedea
....afdda
...afeda
..afedb
..aedcb
.aedcba
aecbba
acba
aba
""")
    cell.part("gland", 4, 13, """
.....aa
...aattba
..atusttra...aa
.atsrrqtsraaatsa
atsqccbrstrauttra
asrcdecbqtsrsqsrb
arqceecbbrsrqccba
abqedcbturrbccba
.abdccsutsqbbba
..abbstssrqbba
...abrrrqqbaa
....abbbbaa
.....aaaa
""")
    return cell


def tendril():
    cell = Cell()
    cell.part("hook", 4, 4, """
...........aaaaaaaa
.........aaddeffeebaa
........aeeddddddeedba
.......aedcbbbbbccdedba
......aeca..aaaaabcceda
......ada..a.....abcdca
...........acba...aceda
............adeba.abdca
.............addcbbceca
..............abcccedba
...............abcddba
...............abccba
""")
    cell.part("coil", 4, 11, """
...aaaaa.........aa
..atuutraa......abba
.atsrrsttra....abrra
atsqbbbrttra..abrssa
atrb...abtsrabbrtsra
asqa....abrsruttsrba
asa......abrsrsrrba
arba......abbqbbba
assba.......aaaaa
arttrbaa
abstsstsraaa
.abrrsrtuttsraaa
..aabqrrssttsrsraaa
....aaaabbqrrssttsrra
........aaabbbrrsttsqa
............aaabbrrrqa
................aabbaa
""")
    return cell


def transfusion():
    cell = Cell()
    cell.part("drop", 6, 3, """
.........aa
........atta
.......atuta
.......atusta
......atuusra
.....atutssra
.....attssssta
....attssssstra
...atutssrsstra
..atuutssrrsstra
.atuutssrrrqsstra
.attusssrrqqqstra
attutsssrrqqqsstra
atuutsssrrqqqqstra
atutsssrrqqqqqssra
attssssrrqqqqqssra
asssssrrqqqqqqsrra
.arssrrqqqqqqrrqa
.arrrrqqqqqqrrrqa
..aqqqqqqqrrrrqa
...abqqrrrrrqqa
....aabqqqqqba
......aaaaaa
""")
    cell.part("cross", 15, 14, """
....aaaaa
....aGGFa
....aGFEa
....aGFEa
aaaaaGFEaaaaa
aGGGGGFFGGGFa
aGFFFFFFFFFEa
aEEEEEFEEEEEa
aaaaaEFEaaaaa
....aEFEa
....aEFEa
....aEEEa
....aaaaa
""")
    return cell


def acid():
    cell = Cell()
    cell.part("gland", 3, 5, """
.....aaaaa...........aa
...aaeeeddaa.......aapo
..aedcccddeca....aapona
.aedcbbbcdeecaaappomma
aedcpopnmbcdeeeonmmaa
aecoponnnmbcccnmmaa
adbpnonmnmbbbaaaa
adbonnpmmla
acbnonnmmla
abcmnmmmla
.abclllba
..abbbba
...aaaa
""")
    cell.part("drips", 7, 12, """
.................a
................aoa
....a..........apoa
...aoa.........aona
..apona.........aa
..aonma
...ala....aa
....a....aoa
........apona
.......apoonma
.......aonnnma
........ammma
..aaa....aaa......aa
aanonmaaaaaaaa..aaooa
ammmnononooonnnaaonma
.aalllmmmmmnmmmmmmla
...aaaaaalllllaaaaa
.........aaaaa
""")
    return cell


def shroud():
    cell = Cell()
    cell.part("cyst", 4, 8, """
..........aaaaaa
........aazzzyyxa
.....aaazzyyyyzxxa
....azyzyyxxyyzxxaaa
...azyxyxxxyyzzyxxyxa
..azzyxxxxyyzzzzyxxyxa
..ayxxxxyyzzzzyyxxxyya
.aaxyxxyzyyyyyxxxxyxxa
azyxxyyyyyyxxxxxxxxyyya
ayxxxyyyxxxxcccxxyyzyya
axxxxxxxxccdeedcxxxyyxa
abxxbbxccdeffedcbbxxxba
.abbccbcdeedddccbbxbba
..abddcbccccccbbcccbba
...abbddccccbbbddcbba
.....aabbccdddccbaa
........aabbbbba
""")
    cell.part("motes", 3, 4, """
.................yz
.....za......z...xy
...x.......y..........x
.yz....yx...........zza
.xy..................x
.......................y
...y...........z
.......................a
.x....................yz
.......................x
""")
    return cell


def boil():
    cell = Cell()
    cell.part("vapor", 6, 3, """
......sa........aa
.....ata...a...ara
.....ara..asa.ara
......as..ata.ata
..aa..ata.ara.asa
.ata.ara..ata..ara
.ara..a....aa..ata
..aa...........aa
""")
    cell.part("bubbles", 4, 10, """
.........aaaaa
....aa..atvutqa...aaa
...atra.atssrqa..atuta
....aa..assrrqa..asrqa
.........arrqa....aaa
...aaaaa..aaa.aaaaa
..atuutraa...atvutraa
.atvutsrtraaatusssrtra
.atussrrrsuttssrsrrsra
.atssrrqrsutssrqqrrsra
.arsrrqqrsstsrqqqrrrqa
..arrqqbqrrsrrqqqrrqa
.aabqbccbbqqrqqbqqqbaa
abccbbddcbbqqqbbcccbba
.abedccdddcccccdedcba
..abddccccddddddcbba
...aabbccccccccbba
......aabbbbbbaa
""")
    return cell


def barb():
    cell = Cell()
    cell.part("shaft", 12, 6, """
..a...a
..aca.a
..adsaa
.aefeda
.aefeda
acededca
.aedeca
..aeda
..aeda
..afca
..aeca
..aeca
..aeca
...eda
...eda
...da
...ea
...ea
...e
...f
""")
    return cell


def strand():
    cell = Cell()
    for y in range(0, 32, 8):
        cell.part("cord", 12, y, """
.asutrqa
.attsrqa
.atrssqa
asrqttra
asrrutsq
.artutqa
.astsrqa
.atrssqa
""")
    return cell


def hook():
    """A curved chitin barb growing from the end of the vascular cord."""
    cell = Cell()
    cell.part("root", 8, 4, """
..aaa..aa
..artaaura
...artusrra
....atuutsra
....arstutsa
....aqrsstsa
.....aqrrrsa
......aqrrra
.......aqrra
.......aqrra
""")
    cell.part("hook", 7, 9, """
.......aaaaaa
......aefedcba
......afedccba
.......aedcbba
.......aedcbba
.......aedcbba
.a.....aedcbba
.aa....aedcbba
.afa...aedccba
.afeaa.aedcba
.afedaaaedcba
.adefeedecbba
.abdeeeecbba
..abcddcbba
...abbbbaa
....aaaa
""")
    cell.part("collar", 13, 9, """
..atutsra
.asttsrqa
.arrqaa
.a
""")
    return cell


def rush(frame):
    """Paired rising chevrons and sparks leave the middle free for the host."""
    cell = Cell()
    for side in range(2):
        for start in (0, 4):
            age = (frame + start) % 8
            x = 1 if not side else 30
            y = 24 - 3 * age
            cell.part("arrows", x, y, """
...q
..qzq
.qzvyq
qzx.xyq
qx...xq
q.....q
""", mirror=bool(side))
            if age in (0, 7):
                cell.part("arrows", x, y, "...x\n..xyx\n.xyzyx\nxy...yx", mirror=bool(side))

        for px, start in ((1, 0), (8, 2), (5, 6), (10, 4)):
            age = (frame + start + side * 3) % 8
            cell.part("streaks", px if not side else 31 - px, 28 - 3 * age,
                      ("x", "y\nx", "z\ny\nx", "v\nz\ny\nx", "z\ny\nx", "y\nx", "x", ".")[age])
    return cell


def pool(frame):
    """An uneven three-tile slick with a bright meniscus and staggered bubble bursts."""
    cell = Cell((96, 96))
    film = cell.layers["film"] = Image.new("RGBA", cell.size)
    edge = cell.layers["rim"] = Image.new("RGBA", cell.size)
    phase = tau * frame / 8
    for y in range(96):
        for x in range(96):
            u, v = x - 47.5, y - 47.5
            ripple = sin(x * 0.39 + y * 0.17) + cos(y * 0.49 - x * 0.12)
            curl = sin(y * 0.23 + x * 0.22) + cos(x * 0.24 - y * 0.07)
            depth = 44.8 + ripple + 1.35 * curl - (u * u + v * v) ** 0.5
            if depth < 0:
                continue
            if depth < 4:
                lit = depth + 0.45 * sin(phase + x * 0.24 + y * 0.25)
                key = "a" if depth < 1 and v > 0 else "l" if depth < 1 else "n" if lit < 3 else "m"
                if 1 <= depth < 2 and ripple > 0:
                    key = "p" if lit < 1.6 and v < 0 else "o"
                edge.putpixel((x, y), (*PAL[key], 245))
                continue
            wave = sin(phase + depth * 0.55 + curl) + ripple * 0.6 + curl
            key, alpha = (("o", 190) if wave > 3 else ("n", 185) if wave > 1.5 else
                          ("m", 180) if wave > -1 else ("l", 180) if wave > -2.5 else ("a", 145))
            film.putpixel((x, y), (*PAL[key], alpha))

    for x, y in ((5, 23), (20, 10), (77, 12), (88, 30), (92, 54),
                 (82, 77), (40, 92), (15, 77), (10, 70), (1, 40)):
        cell.part("spatter", x, y, ".ln.\nlpon\nlnml\n.ll.")
        cell.part("spatter", min(x + 3, 95), y - 3, "n\nl")

    bubbles = (
        "...on.\n..nmmn\n...ll",
        "..noon\n.nopomn\n.nnmmln\n..llll",
        "..nooon\n.nppnnon\n.opnnnmn\n.nnnmmml\n.lmmmlll\n..lllll",
        "..nooon\n.nppnoon\n.opnonnn\n.onnnmmm\n.nnnmmml\n.lmmllll\n..lllll",
        ".o..p..n\n...n.n\nn..lll..o\n.nmmllln\n..nnnnn",
        "...o....p\n.o.....n\n..nnnnn\n.n.....n\n.l.....l\n..nnnnn",
        "p......n\n....o\n..nn.nn\nn.......n\nl.......l\n.n.....n\n...nnn",
        ".........\n..n...n\nn.......n\n.........\n.n.....n",
    )
    sites = ((25, 30, 2), (48, 17, 7), (69, 24, 4), (79, 45, 0), (66, 65, 3),
             (44, 77, 5), (24, 66, 1), (12, 49, 6), (38, 48, 0), (52, 33, 6),
             (52, 59, 2), (61, 46, 4), (35, 18, 5), (33, 58, 7), (22, 43, 3))
    for x, y, start in sites:
        age = (frame + start) % 8
        cell.part("bubbles", x - 4, y - (1, 2, 4, 5, 5, 5, 6, 3)[age], bubbles[age])
        cell.part("bubbles", x + 3, y + 3, (".n.\nnon\n.l.", ".o\nnn\nll", "o.n", ".")[age % 4])
    return cell


def scald(frame):
    """A wet central stain, fresh radial spray and two alternating runs of blood."""
    cell = Cell()
    cell.part("splatter", 5, 5, """
...UT..........U
..STT..U
....ST....U...T
.....T....UT.ST
.....RU.T.ST.T....U
..U..STU..SSTU..UT
...ST.UT.TTTU..T
....TUUSVUVUTSUT
.....STUVVUUUTU.....U
..T..SUUVTUTUUS..UTT
..STUUTTTUUTTTUUT
....STUTUUTSTSS..S
....T.STUTSSUTTS
..UT..RTSS..ST.TUT
......ST.R...S..ST
...U.T.R.....T.....U
....U....T...S
...S.........R
""")
    for x, y, start in ((11, 18, 0), (18, 19, 4), (14, 17, 2)):
        phase = (frame + start) % 8
        length = (1, 2, 3, 4, 4, 3, 2, 1)[phase]
        cell.part("drips", x, y, "S\n" * length + ("UT\nR" if phase < 5 else "R"))
        if phase >= 5:
            cell.part("drips", x, y + 5 + (phase - 5) * 2, ("U\nTS", "T\nR", "S")[phase - 5])

    for dx, dy, start in ((-10, -5, 0), (-6, -10, 4), (2, -11, 1), (10, -9, 6),
                          (12, -3, 3), (10, 6, 0), (-9, 7, 3), (-12, 1, 5)):
        phase = (frame + start) % 8
        radius = (0.53, 0.74, 0.91, 1, 1.08, 1.14, 1.19, 1.22)[phase]
        x = 15 + round(dx * radius)
        y = 15 + round(dy * radius) + (0, -1, -1, -1, 0, 1, 2, 4)[phase]
        cell.part("spray", x, y, ("V", "VU\nT", "WU\nTS", "U\nT", "UT", "U", "S", ".")[phase])
    return cell


def shroud_cloud():
    """Overlapping eddies with a stationary six-tile footprint and a looping turbulent surface."""
    size = 192
    # Lobes are placed by hand to avoid a regular ring or a square tile boundary.
    lobes = ((-36, -56, 27), (-1, -67, 25), (33, -56, 30), (57, -38, 21),
             (73, -10, 21), (65, 17, 24), (52, 43, 26), (24, 64, 26),
             (-10, 68, 23), (-42, 52, 26), (-64, 30, 21), (-69, 4, 23),
             (-62, -21, 24), (-35, -20, 33), (9, -32, 32), (35, 0, 36),
             (8, 29, 34), (-29, 20, 32), (0, 0, 28))
    rng = Random(291)
    layers = []
    for width in (14, 28, 64, 116, size):
        noise = Image.frombytes("L", (width, width), rng.randbytes(width * width))
        layers.append(noise.resize((size, size), Image.Resampling.BILINEAR))
    broad, curl, mist, fleck, dust = [layer.load() for layer in layers]
    shades = [(*PAL[key], alpha) for key, alpha in zip("HIJKLMNO", (40, 84, 119, 142, 165, 181, 190, 219))]
    for frame in range(10):
        angle = tau * frame / 10
        cell = Cell((size, size))
        for name in ("haze", "billows", "embers"):
            cell.layers[name] = Image.new("RGBA", cell.size)
        haze, clouds, sparks = [layer.load() for layer in cell.layers.values()]
        density = [0.0] * (size * size)
        for i, (x, y, radius) in enumerate(lobes):
            phase = angle + i * 2.4
            cx = 96 + x + round(2.5 * cos(phase))
            cy = 96 + y + round(2 * sin(phase))
            r = radius + round(2 * sin(phase + 2))
            for py in range(max(0, cy - r), min(size, cy + r + 1)):
                for px in range(max(0, cx - r), min(size, cx + r + 1)):
                    strength = 1 - ((px - cx) ** 2 + (py - cy) ** 2) / (r * r)
                    index = py * size + px
                    density[index] = max(density[index], strength)
        for y in range(size):
            for x in range(size):
                a = (x + round(3 * sin(angle + y / 12))) % size
                b = (y + round(3 * cos(angle + x / 16))) % size
                grain = dust[x, y]
                turbulence = (broad[a, b] - 128) / 400 + (curl[x, b] - 128) / 490
                texture = (mist[a, b] - 128) / 550 + (fleck[x, y] - 128) / 660 + (grain - 128) / 850
                cover = density[y * size + x]
                value = cover * 0.96 + turbulence + texture - 0.125
                if cover > 0.16 and grain < 7 and fleck[a, b] > 137:
                    sparks[x, y] = shades[7 if value > 0.36 else 5]
                elif cover > 0 and value > 0.16:
                    clouds[x, y] = shades[min(6, int(value * 6))]
                elif cover > 0 or (x - 96) ** 2 + (y - 96) ** 2 < 85 ** 2:
                    haze[x, y] = shades[0]
        yield cell


def artwork():
    yield "suppressant", "icon", [suppressant()]
    for side in ("left", "right"):
        yield "suppressant", "inhand-" + side, hands(side == "left")
    for implant in (mycelium, dermis, muscle, membrane, heart, surge, clot, sense,
                    spines, tendril, transfusion, acid, shroud, boil, goo, ichor):
        yield "implants", implant.__name__, [implant()]
    for effect in (barb, strand):
        yield "effects", effect.__name__, [effect()]
    yield "effects", "hook", [hook()]
    yield "effects", "rush", [rush(phase) for phase in range(8)]
    yield "acid", "pool", [pool(phase) for phase in range(8)]
    yield "effects", "scald", [scald(phase) for phase in range(8)]
    yield "shroud", "swarm", list(shroud_cloud())
    for name, layer in gauge().items():
        yield "gauge", name, [layer]


def build(folder):
    specs = {}
    for meta in folder.glob("*.rsi/meta.json"):
        for state in json.loads(meta.read_text(encoding="utf-8"))["states"]:
            specs[meta.parent.stem, state["name"]] = state
    for pack, name, cells in artwork():
        state = specs.pop((pack, name))
        count = sum(map(len, state["delays"])) if "delays" in state else state.get("directions", 1)
        if count != len(cells):
            raise ValueError(f"{pack}/{name} requires {count} cells")
        width, height = cells[0].size
        sheet = Image.new("RGBA", (width * count, height))
        for index, cell in enumerate(cells):
            sheet.paste(cell.flatten(), (index * width, 0))
        sheet.save(folder / (pack + ".rsi") / (name + ".png"))
    if specs:
        raise ValueError(f"Missing art for {list(specs)}")


if __name__ == "__main__":
    build(OUT)
