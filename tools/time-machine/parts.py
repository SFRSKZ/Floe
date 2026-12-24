
import bpy, math, struct, gzip, random, sys
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import numpy as np
random.seed(4)
BRASS,POL,COPPER,STEEL,WOOD,OX,GLASS,FIL,DIGIT,ENGR=range(10)
tau=math.tau
parts={}
def clean():
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
def from_curve(polys, half, bevel, z=0):
    c=bpy.data.curves.new('c','CURVE'); c.dimensions='2D'; c.fill_mode='BOTH'
    c.extrude=max(half-bevel,0.001); c.bevel_depth=bevel; c.bevel_resolution=0; c.offset=-bevel
    for p in polys:
        s=c.splines.new('POLY'); s.points.add(len(p)-1); s.use_cyclic_u=True
        for i,q in enumerate(p): s.points[i].co=(q[0],q[1],0,1)
    o=bpy.data.objects.new('o',c); bpy.context.collection.objects.link(o)
    me=bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    v=[(x.co.x,x.co.y,x.co.z+z) for x in me.vertices]; f=[tuple(p.vertices) for p in me.polygons]
    bpy.data.objects.remove(o); return v,f
def lathe(prof, seg=48, a0=0, a1=tau, closed=True):
    if abs(a1-a0-tau)<1e-6: seg=max(6,int(seg*.45)) if seg<100 else 60
    full=abs(a1-a0-tau)<1e-6; n=seg if full else seg+1
    v=[];f=[];m=len(prof)
    for i in range(n):
        a=a0+(a1-a0)*i/seg; ca,sa=math.cos(a),math.sin(a)
        for r,z in prof: v.append((r*ca,r*sa,z))
    for i in range(seg):
        j=(i+1)%n
        for k in range(m if closed else m-1):
            l=(k+1)%m; q=(i*m+k,j*m+k,j*m+l,i*m+l)
            f.append(q)
    if not full and closed:
        f.append(tuple(range(m))[::-1]); f.append(tuple((n-1)*m+k for k in range(m)))
    return v,f
def box(x0,x1,y0,y1,z0,z1,b):
    v,f=from_curve([[(x0,y0),(x1,y0),(x1,y1),(x0,y1)]],(z1-z0)/2,b,(z0+z1)/2); return v,f
def rotv(vf,fn): return [fn(p) for p in vf[0]],vf[1]
def add(name, items, angle=32, ao=5.0):
    """items: (verts,faces,mat)"""
    V=[];F=[];M=[]
    for v,f,m in items:
        b=len(V); V+=v; F+=[tuple(i+b for i in q) for q in f]; M+=[m]*len(f)
    me=bpy.data.meshes.new(name); me.from_pydata(V,[],F); 
    for i,p in enumerate(me.polygons): p.material_index=0; p.use_smooth=True
    at=me.attributes.new('mt','INT','FACE'); at.data.foreach_set('value',M)
    import bmesh
    bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-4)
    bmesh.ops.dissolve_degenerate(bm,edges=bm.edges,dist=1e-5)
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces); bm.to_mesh(me); bm.free()
    me.set_sharp_from_angle(angle=math.radians(angle)); me.calc_loop_triangles()
    bvh=BVHTree.FromPolygons([v.co.copy() for v in me.vertices],[tuple(p.vertices) for p in me.polygons])
    dirs=[]
    for i in range(40):
        u=(i+.5)/40; ph=i*2.399963; r=math.sqrt(u); dirs.append((r*math.cos(ph),r*math.sin(ph),math.sqrt(1-u)))
    cache={};verts=[];idx=[];mt=me.attributes['mt'].data
    for t in me.loop_triangles:
        mat=mt[t.polygon_index].value
        for l in t.loops:
            p=me.vertices[me.loops[l].vertex_index].co; n=Vector(me.corner_normals[l].vector)
            k=(round(p.x,3),round(p.y,3),round(p.z,3),round(n.x,2),round(n.y,2),round(n.z,2),mat)
            if k not in cache:
                a=1.0
                if mat!=GLASS:
                    t1=n.orthogonal().normalized(); t2=n.cross(t1); h=0
                    for d in dirs:
                        w=t1*d[0]+t2*d[1]+n*d[2]; hit=bvh.ray_cast(p+n*0.03,w,ao)
                        if hit[0] is not None: h+=1-(hit[3]/ao)**.6
                    a=1-h/len(dirs)
                cache[k]=len(verts); verts.append((p.x,p.y,p.z,n.x,n.y,n.z,a,float(mat)))
            idx.append(cache[k])
    parts[name]=(np.array(verts,np.float32),np.array(idx,np.uint32)); print(name,len(verts),len(idx)//3)
    bpy.data.meshes.remove(me)
def circ(r,n=48,cx=0,cy=0,rev=False):
    p=[(cx+r*math.cos(tau*i/n),cy+r*math.sin(tau*i/n)) for i in range(n)]
    return p[::-1] if rev else p
def gear_outline(N,mod):
    rp=N*mod/2; ro=rp+mod*.92; ri=rp-mod*1.1; p=[]
    for i in range(N):
        a=tau*i/N; w=tau/N
        for da,r in((-.34,ri),(-.22,rp+mod*.1),(-.12,ro),(.12,ro),(.22,rp+mod*.1),(.34,ri)):
            p.append((r*math.cos(a+da*w),r*math.sin(a+da*w)))
    return p,rp,ri
def window(r0,r1,a0,a1,rr=.8,n=5):
    # a rounded sector between two spokes of constant width
    p=[]
    for i in range(n+1): a=a0[1]+(a1[1]-a0[1])*i/n; p.append((r1*math.cos(a),r1*math.sin(a)))
    for i in range(n+1): a=a1[0]+(a0[0]-a1[0])*i/n; p.append((r0*math.cos(a),r0*math.sin(a)))
    # chaikin twice for soft corners
    for _ in range(1):
        q=[]
        for i in range(len(p)):
            A=p[i];B=p[(i+1)%len(p)]; q+= [(A[0]*.8+B[0]*.2,A[1]*.8+B[1]*.2),(A[0]*.2+B[0]*.8,A[1]*.2+B[1]*.8)]
        p=q
    return p
def gear(name,N,spokes,mat,half=1.7,mod=2.0,hub=None):
    out,rp,ri=gear_outline(N,mod); rim=ri-2.0; hub=hub or max(3.2,rp*.24); polys=[out]
    sw=max(1.5,rp*.13)
    if spokes and rim-hub>3:
        for i in range(spokes):
            b=tau*i/spokes; e=tau*(i+1)/spokes; r0=hub+1.0
            polys.append(window(r0,rim,(b+math.asin(min(.95,sw/2/r0)),b+math.asin(sw/2/rim)),(e-math.asin(min(.95,sw/2/r0)),e-math.asin(sw/2/rim))))
    v,f=from_curve(polys,half,.32)
    items=[(v,f,mat)]
    h=half
    # raised rim ring, turned hub, screw heads
    if spokes:
        v,f=lathe([(rim+.5,h-.05),(rim+.65,h+.45),(ri-.75,h+.45),(ri-.6,h-.05)],64,closed=False); items.append((v,f,POL if mat!=STEEL else STEEL))
    v,f=lathe([(0,h+3.1),(.9,h+3.05),(1.3,h+2.6),(1.35,h+1.9),(2.2,h+1.8),(2.5,h+1.4),(2.55,h+.7),(hub-.2,h+.6),(hub,h+.3),(hub,h-.2)],36,closed=False); items.append((v,f,POL))
    if rp>14:
        for i in range(spokes):
            a=tau*(i+.0)/spokes; rr=(hub+rim)/2
            v,f=lathe([(0,h+.55),(.5,h+.5),(.75,h+.2),(.75,h-.1)],10,closed=False); v=[(x+rr*math.cos(a),y+rr*math.sin(a),z) for x,y,z in v]; items.append((v,f,STEEL))
    add(name,items)
gear('gear12',12,4,STEEL,hub=3.4); gear('gear16',16,5,COPPER); gear('gear22',22,5,BRASS); gear('gear30',30,6,BRASS); gear('gear38',38,7,COPPER,hub=5.5)

# --- the great wheel, axis z ---
ringp=[(29.0,-2.2),(29.0,2.0),(29.5,2.6),(30.5,2.6),(30.9,1.9),(37.0,1.9),(37.4,2.7),(38.8,2.7),(39.3,2.1),(39.3,-2.2)]
it=[]
v,f=lathe(ringp,120)
# the flat face between r 31 and 37 is engraved
fm=[]
for q in f:
    rs=[math.hypot(v[i][0],v[i][1]) for i in q]; zs=[v[i][2] for i in q]
    fm.append(ENGR if min(zs)>1.85 and max(zs)<1.95 and min(rs)>30.5 else BRASS)
it.append((v,[q for q,m in zip(f,fm) if m==BRASS],BRASS)); it.append((v,[q for q,m in zip(f,fm) if m==ENGR],ENGR))
for i in range(28):
    a=tau*(i+.5)/28; w,g=lathe([(0,3.35),(.45,3.3),(.7,3.0),(.7,2.6)],8,closed=False); it.append(([(x+38.1*math.cos(a),y+38.1*math.sin(a),z) for x,y,z in w],g,POL))
# blade carriers: brass clamps on the rim, one pair per blade
for b in range(7):
    for s in (-1,1):
        a=tau*b/7+s*math.radians(18.5); w,g=box(38.5,63.5,-.75,.75,-1.2,1.2,.3)
        # the bar follows the blade's bow
        w=[(x,y,z+2.2+3.4*math.sin(max(0,min(1,(x-38.5)/25))*math.pi*.62)) for x,y,z in w]
        ca,sa=math.cos(a),math.sin(a); it.append(([(x*ca-y*sa,x*sa+y*ca,z) for x,y,z in w],g,POL))
add('ring',it)
# ribbed blade: slats of glass following a bow, like the lenses in the film
it=[]; n=5
for k in range(n):
    r0=40.2+k*4.7; r1=r0+4.0; rm=(r0+r1)/2; zc=2.2+3.4*math.sin((rm-38.5)/25*math.pi*.62)
    prof=[(r0,zc-.5),(r0+.15,zc+.35),(r0+.9,zc+1.5),(rm,zc+2.0),(r1-.9,zc+1.5),(r1-.15,zc+.35),(r1,zc-.5),(rm,zc-.9)]
    v,f=lathe(prof,10,math.radians(-18.5),math.radians(18.5)); it.append((v,f,GLASS))
add('blade',it,45)
# the inner lens: concentric rings of glass in a brass spider
it=[]
for k in range(5):
    r0=5.4+k*4.7; r1=r0+3.9; rm=(r0+r1)/2; zc=4.2*(1-(rm/29)**2)
    v,f=lathe([(r0,zc-.6),(r0+.2,zc+.5),(r0+1,zc+1.6),(rm,zc+2.1),(r1-1,zc+1.6),(r1-.2,zc+.4),(r1,zc-.7),(rm,zc-1.0)],72); it.append((v,f,GLASS))
add('lens',it,45)
it=[]
for i in range(6):
    a=tau*i/6; w,g=box(3,29.4,-.45,.45,-1.6,-.4,.15); ca,sa=math.cos(a),math.sin(a); it.append(([(x*ca-y*sa,x*sa+y*ca,z+2.0*(1-(math.hypot(x,y)/29)**2)) for x,y,z in w],g,POL))
v,f=lathe([(0,7.4),(1.6,7.2),(2.8,6.3),(3.1,5.2),(4.0,5.0),(4.3,4.4),(4.3,1),(3,-.5)],36,closed=False); it.append((v,f,POL))
add('spider',it)
# fixed struts: collared tubes from the rim to the hub, as in the machine
def tube(L,mat=BRASS):
    p=[(0,0),(1.5,0),(1.5,1),(2.1,1.15),(2.1,2.4),(1.5,2.6),(1.5,L*.34),(2.0,L*.35),(2.25,L*.37),(2.25,L*.45),(2.0,L*.47),(1.7,L*.48),(1.7,L*.8),(2.2,L*.81),(2.2,L*.88),(1.6,L*.9),(1.6,L),(0,L)]
    return lathe(p,24,closed=False)
it=[]
for a in (math.radians(100),math.radians(220),math.radians(340)):
    v,f=tube(33); v=[(z,x,y+6.2-z*.07) for x,y,z in v]; ca,sa=math.cos(a),math.sin(a); it.append(([(x*ca-y*sa,x*sa+y*ca,z) for x,y,z in v],f,BRASS))
v,f=lathe([(0,10.4),(1.8,10.2),(3.2,9.4),(4.0,8.2),(4.2,6.6),(5.2,6.4),(5.4,5.6),(5.4,4.6),(4,4.4)],40,closed=False); it.append((v,f,POL))
add('strut',it)

# --- a column (axis y): socket, ribbed glass, crown ---
def yax(vf): return [(x,z,-y) for x,y,z in vf[0]],vf[1]
soc=[(0,0),(7.4,0),(7.9,.4),(7.9,1.5),(7.3,2.0),(6.6,2.2),(6.4,3.4),(6.9,3.8),(6.9,4.7),(6.3,5.1),(5.3,5.3),(5.0,5.6),(4.75,5.4),(4.75,0)]
it=[(*yax(lathe(soc,40,closed=False)),BRASS)]
v,f=yax(lathe([(6.95,3.9),(7.25,4.05),(7.25,4.45),(6.95,4.6)],40,closed=False)); it.append((v,f,OX))
add('socket',it)
p=[];L=48.0;k=int(L/3.6)
for i in range(k):
    y=-i*3.6
    p+=[(3.7,y-.0),(4.3,y-.45),(4.5,y-1.4),(4.3,y-2.6),(3.7,y-3.15)]
add('glass',[(*yax(lathe(p,24,closed=False)),GLASS)],60)
add('filament',[(*yax(lathe([(0,0),(1.35,-.3),(1.35,-L),(0,-L)],10,closed=False)),FIL)],60)
crown=[(4.0,-1.2),(4.8,-1.0),(5.0,-.6),(5.0,.5),(4.6,.9),(4.6,1.5),(5.1,1.8),(5.1,2.6),(4.4,3.1),(3.0,3.6),(1.8,4.2),(1.3,5.0),(1.7,5.5),(1.9,6.1),(1.6,6.8),(.8,7.3),(0,7.4)]
it=[(*yax(lathe(crown,36,closed=False)),POL)]
kn=[]
for i in range(12):
    a=tau*i/12; r=5.0+(0); kn.append((r,a))
for r,a in kn:
    w,g=box(-.28,.28,-.5,.45,4.8,5.35,.1); ca,sa=math.cos(a),math.sin(a); it.append(([(x*ca+z*sa,y,-x*sa+z*ca) for x,y,z in w],g,BRASS))
# two steel guide rods down the glass
for a in (0.6,0.6+tau/3,0.6+2*tau/3):
    w,g=yax(lathe([(.42,-.8),(.42,-L)],8,closed=False)); it.append(([(x+4.95*math.sin(a),y,z+4.95*math.cos(a)) for x,y,z in w],g,STEEL))
add('crown',it)

# --- counter bank (axis z local, turned to x by the scene) ---
dr=[(3,-5.2),(7.0,-5.2),(7.45,-4.95),(7.5,-4.5),(7.5,4.5),(7.45,4.95),(7.0,5.2),(3,5.2)]
v,f=lathe(dr,60,closed=False); add('digit',[(v,f,DIGIT)],25)
# blank drum: a turned barrel of discs, like the chronometer's
p=[(2,-5.4)]
for i in range(5):
    z=-5.3+i*2.14; p+=[(6.7,z),(7.4,z+.25),(7.4,z+1.35),(6.7,z+1.6),(5.6,z+1.65),(5.6,z+2.05)]
p+=[(2,5.4)]
v,f=lathe(p,40,closed=False); it=[(v,f,BRASS)]
for i in range(12):
    a=tau*i/12
    for kk in (2,):
        w,g=box(6.9,7.75,-.5,.5,-5.05+kk*2.14,-3.95+kk*2.14,.15); ca,sa=math.cos(a),math.sin(a); it.append(([(x*ca-y*sa,x*sa+y*ca,z) for x,y,z in w],g,POL))
add('barrel',it)
# bearing bracket between drums
it=[]
pr=[(-2.4,-9),(2.4,-9),(2.4,-3)]+[(3.1*math.cos(a),3.1*math.sin(a)) for a in [ -.6+ (math.pi+1.2)*i/14 for i in range(15)]]+[(-2.4,-3)]
v,f=from_curve([pr],.55,.2); it.append(([(z,y,x+0) for x,y,z in v],f,POL))
add('bracket',it)
# one bay of the frame, 22 wide: wood sill, brass trims, back plate, rails
W=11.0
it=[]
def bx(*a): 
    it.append((*box(*a[:7]),a[7]))
bx(-W-.4,W+.4,-1.0,2.6,-11,11.5,.5,WOOD); bx(-W-.4,W+.4,2.5,3.2,-11,10.4,.2,POL)
bx(-W-.4,W+.4,3,19,-10.5,-8.6,.3,WOOD); bx(-W-.4,W+.4,18.6,20.0,-10.8,3.2,.3,BRASS)
def xtube(y,z,r,mat):
    v,f=lathe([(r,-W-.05),(r,W+.05)],16,closed=False); it.append(([(zz,y+x,z+yy) for x,yy,zz in v],f,mat))
xtube(18.7,3.6,1.25,POL); xtube(1.0,11.7,.7,POL)
v,f=lathe([(1.2,-1.6),(2.0,-1.4),(2.0,1.4),(1.2,1.6)],20,closed=False); it.append(([(zz+W,18.7+x,3.6+yy) for x,yy,zz in v],f,BRASS))
for sx in (-6,6):
    v,f=lathe([(0,.9),(.6,.8),(.95,.3),(.95,0)],10,closed=False); it.append(([(x+sx,z+19.9,y+1.2) for x,y,z in v],f,STEEL))
add('bay',it)
# end post with a ball finial
post=[(0,-1),(5.4,-1),(5.4,1.4),(4.6,2),(3.6,2.6),(3.2,4),(3.0,15),(3.6,16),(4.6,16.6),(4.6,18.4),(3.6,19),(3.0,20),(2.8,30),(3.6,31),(4.4,31.8),(4.4,33),(3,33.8),(1.8,35),(1.6,36),(2.6,36.8),(3.6,38.4),(3.9,40),(3.6,41.6),(2.6,43.2),(1.2,44),(.8,45),(.9,46),(0,47.2)]
add('post',[(*yax(lathe(post,32,closed=False)),BRASS),(*yax(lathe([(3.05,21),(3.3,21.3),(3.3,28.7),(3.05,29)],32,closed=False)),OX)])

b=struct.pack('<I',len(parts))
for n,(v,i) in parts.items():
    nb=n.encode().ljust(16,b'\0'); b+=nb+struct.pack('<II',len(v),len(i))
for n,(v,i) in parts.items(): b+=v.tobytes()+i.tobytes()
open('Y:/temp/ai/zaman/parts.bin.gz','wb').write(gzip.compress(b,9)); print('TOTAL',sum(len(v) for v,_ in parts.values()),len(b))
