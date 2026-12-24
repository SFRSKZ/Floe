
from PIL import Image,ImageDraw,ImageFont
import os
F='C:/Windows/Fonts/BOD_B.TTF'; F=F if os.path.exists(F) else 'C:/Windows/Fonts/georgiab.ttf'
im=Image.new('L',(320,1536),0)
def cell(t,x,w,y,mh=100,mw=None):
    f=ImageFont.truetype(F,150);d=ImageDraw.Draw(im);b=d.textbbox((0,0),t,font=f);s=Image.new('L',(b[2]-b[0]+4,b[3]-b[1]+4),0);ImageDraw.Draw(s).text((2-b[0],2-b[1]),t,font=f,fill=255)
    W=min(int(s.width*mh/s.height),mw or w-28); s=s.resize((W,mh),Image.LANCZOS); im.paste(s,(x+(w-W)//2,y+(128-mh)//2))
for i in range(10): cell(str(i),0,128,i*128,100,92)
for i,m in enumerate('JAN FEB MAR APR MAY JUN JUL AUG SEP OCT NOV DEC'.split()): cell(m,128,192,i*128,78,160)
im.resize((160,768),Image.LANCZOS).save('Y:/temp/ai/floe-zaman/src/Floe.App/Effects/Gpu/TimeMachine/marks.png',optimize=True); print(F)
