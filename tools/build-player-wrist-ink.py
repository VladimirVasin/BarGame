"""Author the hero's faded left forearm ink in the existing SkinForearm UV island."""
import math
from itertools import pairwise
from pathlib import Path

from atlas_kit import PixelCanvas

OUTPUT = Path(__file__).resolve().parents[1] / "Assets/Resources/Player/LeftForearmInk.png"
INK = (85, 98, 108, 255)
WASH = (156, 166, 172, 255)
PAPER = (255, 255, 255, 255)


def paint():
    # Four samples per pixel. Coordinates follow the arm from wrist to elbow.
    sheet = PixelCanvas(1024, 1024)
    sheet.pixels[:] = bytes(PAPER) * 1024**2
    field = PixelCanvas(992, 992)
    field.pixels[:] = bytes(PAPER) * 992**2

    def line(*points, width=1.7, color=INK):
        for (x, y), (u, v) in pairwise(points):
            field.line(round(4*x), round(4*y), round(4*u), round(4*v), color, round(width*2+.5))

    def loop(x, y, w, h, color=PAPER, edge=1.9):
        field.ellipse(4*x, 4*y, 4*w, 4*h, INK)
        field.ellipse(4*x, 4*y, round(4*(w-edge)), round(4*(h-edge)), color)

    # Open shackle and alternating links just above the watch.
    for i in range(31):
        x = 8*i+4
        if 115 < x < 150 or 21 < x < 40:
            continue
        loop(x, 43+round(2*math.sin(i*.6)), 6, 4 if i%2 else 2, WASH, 1.6)
    line((115,42),(117,48),(124,52),(135,52),(144,46),(145,39),(139,34),(133,34),width=3)
    line((117,43),(121,37),(127,37),width=3)
    # Pendant with four suspended ornaments.
    loop(48, 189, 8, 9, WASH, 3)
    line((14,153),(21,167),(34,177),(48,181),(62,177),(76,167),(82,153),(14,153),width=3.2)
    line((21,158),(35,171),(48,175),(62,171),(75,158),(21,158),width=2)
    line((48,175),(48,156),width=4)
    for i,x in enumerate((18,38,58,78)):
        loop(x,147,7,7,WASH)
        for j in range(6):
            u=x+round(math.sin(i+j*1.6)*2)
            loop(u,134-13*j,4 if j%2 else 3,8,WASH,1.9)
        line((x,63),(x-4,54),(x,47),(x+4,54),(x,63))
    # Bent mesh at the elbow.
    for i in range(-2,8):
        line((i*14,242),(i*14+6,221),(i*14+24,206),(i*14+26,196),width=1.2)
    for y in (207,221,236):
        line((0,y+6),(30,y),(65,y-2),(109,y+6),width=1.1)
    # Cone with staggered scales and a long pin.
    for row in range(9):
        count = min(5, 2+row, 10-row)
        for i in range(count):
            x=208+9*i-round(4.5*(count-1))
            y=112+row*9
            loop(x,y,6,8,WASH,1.7)
            line((x-4,y),(x,y-5),(x+4,y),width=1)
    loop(198,193,11,8,WASH)
    loop(216,192,9,7,WASH)
    line((235,102),(238,162),(241,102),(238,85),(235,102))
    loop(238,164,4,6)
    # Flower, leaves, mountains and crescent.
    for i in range(6):
        a=i*math.pi/3
        x,y=145+round(math.cos(a)*12),81+round(math.sin(a)*12)
        loop(x,y,9,10,WASH)
        line((x,y),(145,81))
    loop(145,81,6,6,INK)
    line((134,75),(116,57),(117,68),(134,75),(122,55),(130,58),(140,74))
    line((163,84),(178,75),(176,88),(163,84),(175,99),(164,96),(158,88))
    line((95,114),(109,130),(115,123),(128,135),(140,115),(95,114),width=2.3)
    loop(118,114,6,7,WASH,2.3)
    line((144,114),(159,120),(176,111),(164,110),(158,118),(150,111),(143,108))
    # Crouching long-snouted animal, ball and curling horns.
    line((105,149),(116,154),(120,164),(139,170),(146,181),(153,171),
         (165,177),(162,166),(177,159),(155,158),(144,161),(136,152),(152,146),
         (147,142),(126,148),(122,141),(107,140),(114,147),(105,149),width=2.1)
    loop(156,166,2,2,INK)
    loop(163,143,9,7,WASH)
    for i in range(6):
        line((119+3*i,155+i),(122+3*i,150+i),width=1)
    for sign in (-1,1):
        line(*[(143+sign*x,y) for x,y in ((0,204),(12,212),(24,209),(30,198),
             (25,192),(20,194),(24,200),(20,205),(13,204),(7,199),(6,190),(0,187))],width=2)
        loop(143+sign*5,199,3,4,WASH)
    # Compress the sparse pigment into the same UV chart as the normal/response maps.
    for y in range(248):
        for x in range(248):
            start=16*(y*992+x)
            value=sum(sum(field.pixels[start+i:start+i+16:4]) for i in range(0,4*992*4,992*4))//16
            if value < 255:
                sheet.put(x+516,y+4,(value,255-round((255-value)*.92),255-round((255-value)*.86),255))
    return sheet


if __name__ == "__main__":
    result = paint()
    assert result.png_bytes() == paint().png_bytes()
    result.write_png(OUTPUT)
