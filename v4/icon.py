"""Create the monochrome tray mark and the Windows application icon."""
from pathlib import Path
from PIL import Image, ImageDraw
base=Path(__file__).parent
for key,theme in (('app','color'),('light','light'),('dark','dark')):
    im=Image.new('RGBA',(512,512))
    d=ImageDraw.Draw(im)
    if theme=='color':
        d.rounded_rectangle((20,20,492,492),114,fill='#3f67ba')
    ink='#202020' if theme=='light' else '#ffffff'
    d.arc((79,78,433,432),start=136,end=403,fill=ink,width=40)
    d.line([(144,275),(228,363),(370,191)],fill=ink,width=45,joint='curve')
    for x,y in ((144,275),(370,191),(228,363)):
        d.ellipse((x-22,y-22,x+22,y+22),fill=ink)
    im.save(base/(key+'.ico'),sizes=[(v,v) for v in (16,20,24,32,40,48,64,128,256)])
