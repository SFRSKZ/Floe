
import numpy as np, gzip, struct, os
os.environ["OPENCV_IO_ENABLE_OPENEXR"]="1"
import cv2
from PIL import Image,ImageDraw,ImageFont
h=cv2.imread('Y:/temp/ai/zaman/hdri/env.hdr',-1)[:,:,::-1].astype(np.float32)
h=cv2.resize(h,(256,128),interpolation=cv2.INTER_AREA)
print('mean',h.mean(),'max',h.max())
lum=h.mean(2,keepdims=True)
# the workshop in the film is dark with one hard lamp: deepen the walls, keep the lamps
m=np.median(lum); h=h*np.clip((lum/(m*1.6))**.9,.05,1.0)
yy=(np.arange(128)+.5)/128; floor=np.clip((yy-.55)/.2,0,1)[:,None,None]
h*= (1-floor*.72)
h*= np.array([1.06,.98,.86],np.float32)
h=np.minimum(h,60)/max(h.mean(),1e-6)*.55
W,H=256,128
def dirs(w,hh):
    u=(np.arange(w)+.5)/w; v=(np.arange(hh)+.5)/hh; ph=(u-.5)*2*np.pi; th=v*np.pi
    s=np.sin(th)[:,None]; return np.stack([s*np.sin(ph)[None],np.repeat(np.cos(th)[:,None],w,1),s*np.cos(ph)[None]],-1)
D=dirs(W,H).reshape(-1,3); A=np.sin((np.arange(H)+.5)/H*np.pi); A=np.repeat(A[:,None],W,1).reshape(-1); C=h.reshape(-1,3)
out=[];mips=6
for m_ in range(mips):
    w,hh=W>>m_,H>>m_
    if m_==0: o=h
    else:
        a=(m_/(mips-1))**1.0; a=a*a if False else a**2; a=max(a,.02)
        o=np.zeros((w*hh,3),np.float32); T=dirs(w,hh).reshape(-1,3)
        for i in range(0,len(T),256):
            c=T[i:i+256]@D.T; c=np.clip(c,0,1)
            nh2=(1+c)/2; dd=nh2*(a*a-1)+1; g=a*a/(dd*dd)*c*A
            o[i:i+256]=(g@C)/g.sum(1,keepdims=True)
        o=o.reshape(hh,w,3)
    out.append(np.concatenate([o,np.ones(o.shape[:2]+(1,),np.float32)],-1).astype(np.float16).tobytes())
b=struct.pack('<III',W,H,mips)+b''.join(out)
open('Y:/temp/ai/zaman/env.bin.gz','wb').write(gzip.compress(b,9)); print(len(b))
# brass: colour with the roughness in a separate grey picture
T='Y:/temp/ai/zaman/tex/Metal007/Metal007_1K-JPG_'
c=Image.open(T+'Color.jpg').convert('RGB').resize((512,512),Image.LANCZOS); r=Image.open(T+'Roughness.jpg').convert('L').resize((512,512),Image.LANCZOS)
c.save('Y:/temp/ai/zaman/brass.jpg',quality=90); r.save('Y:/temp/ai/zaman/brass-rough.jpg',quality=88)
print(np.asarray(c).reshape(-1,3).mean(0),np.asarray(r).mean(),np.asarray(r).std())
# digits 0..9 down a strip, to be wrapped round a drum
im=Image.new('L',(128,1280),0);d=ImageDraw.Draw(im);f=ImageFont.truetype('C:/Windows/Fonts/BOD_B.TTF' if os.path.exists('C:/Windows/Fonts/BOD_B.TTF') else 'C:/Windows/Fonts/georgiab.ttf',128)
for i in range(10):
    x0,y0,x1,y1=d.textbbox((0,0),str(i),font=f); s=Image.new('L',(x1-x0+4,y1-y0+4),0); ImageDraw.Draw(s).text((2-x0,2-y0),str(i),font=f,fill=255); s=s.resize((min(int(s.width*104/s.height),108),104),Image.LANCZOS); im.paste(s,((128-s.width)//2,i*128+12))
im.save('Y:/temp/ai/zaman/digits.png')
