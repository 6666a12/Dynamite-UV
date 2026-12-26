"""Optional rebuild of the bundled silent clip. Run after npm run build."""
import os, subprocess
from PIL import Image
import numpy as np

lake = np.float32(Image.open("dist/demo/storyboard/lake.png").convert("RGB").resize((960,540)))
y,x = np.mgrid[0:540,0:960].astype('float32')
x = x/960
y = y/540
with subprocess.Popen([os.environ["DUV_STORYBOARD_FFMPEG"],"-loglevel","error","-y","-f","rawvideo","-pix_fmt","rgb24","-s","960x540","-r","24","-i","-","-an","-c:v","libx264","-crf","19","-pix_fmt","yuv420p","-g","24","-bf","0","-movflags","+faststart","demo/prism/aurora.mp4"],stdin=subprocess.PIPE) as ff:
    for n in range(240):
        t = n*2*np.pi/240
        u = x + .03*np.cos(16*y+t*2)
        height = y-.28-.13*np.sin(u*8+t)-.036*np.cos(23*u-2*t+3*y)
        rays = .5+.28*np.cos(177*u+4*t)+.21*np.sin(367*u-2*t)
        aurora = (np.exp(-abs(height)*8)*(.48+.52*rays)+.36*np.exp(-abs(height)*110))*np.minimum(1,abs(x-.5)*3.4)
        tint = np.stack([.35+.3*np.cos(x*7+t),.64-.34*np.cos(x*7+t),np.ones_like(x)],axis=2)
        rgb = lake*(.86+.1*np.sin(t+4*x))[:,:,None]+aurora[:,:,None]*tint*159
        ff.stdin.write(np.uint8(np.clip(rgb,0,255)).tobytes())
    ff.stdin.close()
    if ff.wait(): raise RuntimeError("Encoding failed")
