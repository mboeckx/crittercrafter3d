# Tiny numpy software rasterizer: renders a textured OBJ from a few angles into one PNG.
import sys, numpy as np
from PIL import Image
def load(path):
    V=[];VT=[];F=[]
    for line in open(path):
        p=line.split()
        if not p: continue
        if p[0]=='v': V.append([float(x) for x in p[1:4]])
        elif p[0]=='vt': VT.append([float(x) for x in p[1:3]])
        elif p[0]=='f':
            F.append([int(x.split('/')[0])-1 for x in p[1:4]])
    return np.array(V),np.array(VT) if VT else None,np.array(F)
def render(V,VT,F,tex,yaw,pitch,W=420,img=None,zb=None,center=None,scale=None,flat=None,shade_on=True):
    c=V.mean(0) if center is None else center; V=V-c
    cy,sy=np.cos(yaw),np.sin(yaw); cp,sp=np.cos(pitch),np.sin(pitch)
    R=np.array([[cy,0,sy],[0,1,0],[-sy,0,cy]]); P=np.array([[1,0,0],[0,cp,-sp],[0,sp,cp]])
    X=V@R.T@P.T
    s=W*0.42/np.abs(X[:,:2]).max() if scale is None else scale
    sx=X[:,0]*s+W/2; syy=W/2-X[:,1]*s; z=X[:,2]
    if img is None: img=np.full((W,W,3),40.0); zb=np.full((W,W),-1e9)
    tri=X[F]; n=np.cross(tri[:,1]-tri[:,0],tri[:,2]-tri[:,0]); n/=np.linalg.norm(n,axis=1,keepdims=True)+1e-12
    light=np.array([0.4,0.6,0.7]); light/=np.linalg.norm(light)
    for fi,f in enumerate(F):
        if n[fi,2]<0: continue  # OBJ is right-handed after export: ccw front faces toward +z viewer
        xs=sx[f]; ys=syy[f]
        x0=int(max(0,np.floor(xs.min())));x1=int(min(W-1,np.ceil(xs.max())))
        y0=int(max(0,np.floor(ys.min())));y1=int(min(W-1,np.ceil(ys.max())))
        if x1<x0 or y1<y0: continue
        gx,gy=np.meshgrid(np.arange(x0,x1+1)+0.5,np.arange(y0,y1+1)+0.5)
        d=(ys[1]-ys[2])*(xs[0]-xs[2])+(xs[2]-xs[1])*(ys[0]-ys[2])
        if abs(d)<1e-12: continue
        a=((ys[1]-ys[2])*(gx-xs[2])+(xs[2]-xs[1])*(gy-ys[2]))/d
        b=((ys[2]-ys[0])*(gx-xs[2])+(xs[0]-xs[2])*(gy-ys[2]))/d
        cc=1-a-b
        m=(a>=0)&(b>=0)&(cc>=0)
        if not m.any(): continue
        zz=a*z[f[0]]+b*z[f[1]]+cc*z[f[2]]
        iy,ix=np.nonzero(m); iy+=y0; ix+=x0; zz=zz[m]
        upd=zz>zb[iy,ix]
        iy,ix,zz=iy[upd],ix[upd],zz[upd]
        zb[iy,ix]=zz
        shade=0.35+0.65*max(0,n[fi]@light) if shade_on else 1.0
        if flat is not None: col=np.array(flat,float)
        elif tex is not None and VT is not None:
            uv=(a[m][upd,None]*VT[f[0]]+b[m][upd,None]*VT[f[1]]+cc[m][upd,None]*VT[f[2]])
            H,Wt=tex.shape[:2]
            tx=np.clip((uv[:,0]*Wt).astype(int),0,Wt-1); ty=np.clip(((1-uv[:,1])*H).astype(int),0,H-1)
            col=tex[ty,tx,:3]
        else: col=np.array([200,200,200])
        img[iy,ix]=col*shade
    return img,zb,c,s
# usage: render_obj.py mesh.obj texture|- out.png [outline_hull.obj] [--flat] [--big]
args=[x for x in sys.argv[1:] if not x.startswith('--')]
flat_light='--flat' in sys.argv  # unlit, as a painted texture is usually shown
obj=args[0]; texp=args[1] if len(args)>1 and args[1]!='-' else None; out=args[2]
hullp=args[3] if len(args)>3 else None
V,VT,F=load(obj); tex=np.array(Image.open(texp).convert('RGB')).astype(float) if texp else None
H=load(hullp) if hullp else None
big='--big' in sys.argv  # one large three-quarter view
views=[(np.radians(a),np.radians(p)) for a,p in ([(35,20)] if big else [(35,20),(-60,15),(180,10),(90,-5)])]
imgs=[]
for a,p in views:
    Wd=900 if big else 420
    img,zb,c,sc=render(V,VT,F,tex,a,p,W=Wd,shade_on=not flat_light)
    if H is not None: img,zb,_,_=render(H[0],None,H[2],None,a,p,W=Wd,img=img,zb=zb,center=c,scale=sc,flat=(18,15,15),shade_on=False)
    imgs.append(img.clip(0,255).astype(np.uint8))
Image.fromarray(np.concatenate(imgs,1)).save(out)
print('saved',out)
