"""Laundry workbench, drying rail, sorting trolley and domestic hardware in site metres."""
from itertools import pairwise
from math import cos, sin, tau


def furnish(kit, root, material):
    p, box, loft, outline = kit.port, kit.box, kit.loft, kit.outline
    iron, linen, panes = kit.geometry(), kit.geometry(), kit.geometry("Glass")
    blue, cream, dark = p.CABIN, p.ROPE, p.DARK

    def rod(a,b,r,c=p.METAL,n=8):
        iron.rod(a,b,r,c,n)

    def line(path,r,c=p.METAL):
        for a,b in pairwise(path):
            rod(a,b,r,c,6)

    def ring(x,y,z,r,t,c=p.EDGE,n=16):
        line([(x+r*cos(tau*i/n),y+r*sin(tau*i/n),z) for i in range(n+1)],t,c)

    def prop(name, origin, build, fabric=False):
        parent = p.empty("MOVE_"+name,root,origin)
        mesh = kit.geometry()
        build(mesh)
        kit.paint_fittings(mesh, "Wash"+("Linen" if fabric else "Metal")+name, parent, material)

    # Old enamel tubs nested on one cabinet. The top lip rolls over the inner wall.
    for j in range(2):
        x,y,z = -.85,1.324+j*.062,-2.045
        loft(iron,[[(x+r*cos(i*tau/18),y+h,z+r*sin(i*tau/18)) for i in range(18)]
                   for h,r in ((0,.19),(.17,.246),(.181,.255),(.192,.25),(.19,.238),(.015,.18))],p.CABIN)
        for s in (-1,1):
            line([(x+s*.227,y+.132,z-.047),(x+s*.286,y+.144,z-.038),
                  (x+s*.286,y+.144,z+.038),(x+s*.227,y+.132,z+.047)],.009)

    # Powder levels differ. The glass shoulders and dark screw lids remain visible above the chalk.
    for i,h in enumerate((.235,.184,.29)):
        x,z = .19+i*.192,-1.89
        rod((x,1.323,z),(x,1.323+h*(.62,.38,.81)[i],z),.075,p.ICE,14)
        panes.rod((x,1.323,z),(x,1.323+h,z),.081,p.GLASS,14)
        rod((x,1.323+h,z),(x,1.352+h,z),.083,p.PAINT,14)
    for i in range(2):
        box(iron,(.83,1.351+.053*i,-1.85),(.136,.054,.084),p.WOOD,.011)
    # Plumbing follows the wall down to each machine inlet.
    for i,x in enumerate((-.8,.5)):
        line([(x,1.30,-2.44),(x,1.65,-2.44),(x,1.65,-2.8),(x,3.46,-2.8)],.034)
        rod((x,2.02,-2.84),(x,2.02,-2.67),.022,p.EDGE)
        ring(x,2.02,-2.67,.079,.009,p.PAINT,10)
        for j in range(4):
            a=j*tau/4
            rod((x,2.02,-2.67),(x+.076*cos(a),2.02+.076*sin(a),-2.67),.007)
        for h in (1.82,2.63,3.22):
            rod((x,h,-2.91),(x,h,-2.78),.049,p.EDGE)
    # Working clock with simple batons, and a caged four-blade fan above the machines.
    rod((-.15,2.45,-2.93),(-.15,2.45,-2.78),.264,p.PAINT,32)
    rod((-.15,2.45,-2.78),(-.15,2.45,-2.77),.236,p.ICE,32)
    for j in range(12):
        a=tau*j/12
        rod((-.15+.18*cos(a),2.45+.18*sin(a),-2.764),(-.15+.219*cos(a),2.45+.219*sin(a),-2.764),
            .009 if j%3==0 else .005,dark,5)
    for j,key in enumerate(("Hour","Minute")):
        prop(key,(-.15,2.45,-2.75+j*.016),
             lambda m,j=j: m.rod((0,-.032,0),(0,.127+.066*j,0),.011-.004*j,dark,6))
    fx,fy = -2.11,2.47
    rod((fx,fy,-2.90),(fx,fy,-2.66),.122,p.PAINT,14)
    for r in (.127,.231,.32):
        ring(fx,fy,-2.58,r,.007,p.EDGE,20)
    for j in range(10):
        a=tau*j/10
        rod((fx,fy,-2.58),(fx+.32*cos(a),fy+.32*sin(a),-2.58),.004,p.METAL,5)

    def rotor(m):
        for j in range(4):
            a=tau*j/4
            loft(m,[[(u*cos(a)-v*sin(a),u*sin(a)+v*cos(a),w+.13*v)
                    for u,v in ((.03,-.017),(.254,-.069),(.29,-.012),(.273,.069),(.035,.021))]
                    for w in (-.008,.008)],p.PAINT)
        m.rod((0,0,-.032),(0,0,.031),.064,p.CABIN,12)
    prop("Fan",(fx,fy,-2.63),rotor)

    # A narrow pressing board on the rear edge of the sorting bench, well behind the basket.
    box(iron,(-2.64,.992,-.178),(1.26,.063,.342),p.PAINT,.026)
    box(linen,(-2.64,1.033,-.178),(1.27,.025,.345),blue,.011)
    for h,c in ((1.046,p.EDGE),(1.065,dark)):
        loft(iron,[[(-2.97+u,h+dy,-.175+v) for u,v in
             ((-.135,-.061),(.038,-.074),(.148,0),(.038,.074),(-.135,.061))]
             for dy in (0,.019 if c==p.EDGE else .086)],c)
    line([(-3.06,1.137,-.175),(-3.06,1.21,-.175),(-3.032,1.23,-.175),(-2.932,1.23,-.175),
          (-2.91,1.15,-.175)],.017,p.WOOD)
    line([(-3.098,1.116,-.175),(-3.19,1.127,-.16),(-3.29,.983,-.15),(-3.51,.947,-.18),
          (-3.59,.65,-.29),(-3.72,.56,-.49),(-3.884,.832,-.54)],.006,dark)
    box(iron,(-3.874,.83,-.54),(.04,.11,.08),p.CABIN,.009)
    for y,z,count in ((1.23,-1.14,8),(2.08,-1.78,5),(.515,-1.80,6),(.525,-.98,5)):
        for i in range(count):
            loft(linen,[[(x,h,zz) for x,zz in outline(-3.42,z,w*.55,w*.433,.018)]
                        for w,h in ((.96,y+.054*i),(1,y+.054*i+.013),(1,y+.054*i+.041),(.96,y+.054*i+.054))],
                 (p.ICE,p.ICE,cream,blue)[i%4])

    # Open wirework, visible gaps and a separate stack of empty baskets on the service wall.
    def basket(x,y,z,scale):
        def rim(h,w):
            return [(u,y+h,v) for u,v in outline(x,z,w*scale,w*scale*.68,.021)]
        for h,w in ((0,.76),(.09,.83),(.182,.89),(.277,1)):
            path=rim(h,w)
            line(path+path[:1],.008,p.EDGE)
        for a,b in zip(rim(0,.76),rim(.277,1)):
            rod(a,b,.008,p.METAL,6)
        for j in range(-2,3):
            rod((x+scale*j*.135,y,z-scale*.25),(x+scale*j*.135,y,z+scale*.25),.006)
    for j in range(3):
        basket(3.245,.015+j*.151,.343,.587)
    basket(-2.60,.014,.275,.73)
    for j in range(4):
        box(linen,(-2.63+.036*sin(j),.062+.079*j,.276),(.46,.09,.28),(blue,cream)[j%2],.033)
    # A white hand towel straddles the trolley rail, visible between the supports.
    def personal(m):
        for s in (-1,1):
            loft(m,[[(xx,h,zz) for xx,zz in outline(0,s*z,.194,.014,.003)]
                    for h,z in ((0,.009),(-.033,.034),(-.156,.037),(-.271,.042))],p.ICE)
        box(m,(0,0,0),(.194,.024,.051),p.ICE,.008)
    prop("OwnTowel",(2.766,1.003,.62),personal,True)

    # Rectangular cold repair tiles and a trapped drain by the washers. Dry concrete in the aisle.
    for i in range(6):
        for j in range(2):
            x,z=-1.156+.402*i,-1.34+.4*j
            if (i,j)==(3,0):
                box(iron,(x,.006,z),(.39,.013,.39),dark,.005)
                for k in range(10):
                    box(iron,(x-.175+k*.039,.015,z),(.017,.01,.356),p.EDGE,.003)
            else:
                box(iron,(x,.007,z),(.397,.014,.395),p.EDGE,.004)
    # Chipped limewash at the sill, window condensation concentrated at the bottom edge.
    for i in range(28):
        x=-1.45+i*.086
        w=.019+.026*(1+sin(7*i))
        h=.025+.057*(1+cos(i*4))
        iron.add([(x,.794,3.124),(x+w,.784,3.124),(x+w*.75,.77-h,3.124),
                  (x,.757-h*.46,3.124)],[(0,3,2,1)],p.EDGE,solid=False)
        panes.rod((x,.9,3.024),(x,.94+h,3.024),.007,p.GLASS,5)
    for x in (-.8,.5):
        for j in range(13):
            a=tau*(.55+.39*j/12)
            q=(x+.285*cos(a),.78+.285*sin(a),-1.454)
            panes.rod(q,(q[0],q[1]+.012+.017*(j%4),q[2]),.005,p.GLASS,5)

    # Long gutter return, stained collars and lime deposits. Both ends are fixed to the facade.
    line([(-4.01,3.405,3.18),(-3.78,3.405,3.18),(-3.78,.28,3.18),(-3.78,.16,3.248)],.054,p.PAINT)
    for h in (.38,1.6,2.95):
        rod((-3.78,h,3.096),(-3.78,h,3.211),.067)
        for i in range(3):
            rod((-3.82+.018*i,h,3.13),(-3.82+.018*i,h-.078-.031*i,3.13),.006,p.CABIN,5)
    # Pins attach to the high rail. All hanging edges remain above the public route.
    rod((1.59,2.634,2.54),(4.05,2.634,2.54),.008)
    rod((4.05,2.634,2.54),(4.05,2.634,2.90),.012)
    for j,(x,w,length) in enumerate(((2.12,.79,.514),(2.87,.479,.39),(3.56,.678,.56))):
        for s in (-1,1):
            box(iron,(x+s*w*.39,2.638,2.54),(.028,.079,.038),p.WOOD,.006)
        def hanging(m,w=w,length=length,j=j):
            loft(m,[[(xx,-u*length,zz) for xx,zz in outline(.012*sin(5*u),.028*u*u,w,.012,.004)]
                    for u in (0,.25,.58,.95,1)],(p.ICE,p.CABIN,p.ROPE)[j])
        prop("Sheet"+str(j),(x,2.634,2.54),hanging,True)
    kit.paint_fittings(iron,"WashMetal",root,material)
    kit.paint_fittings(linen,"WashLinen",root,material)
    kit.emit(panes,"WashMist",root,material)
