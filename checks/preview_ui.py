"""Render synthetic WinUI data and check the appearance of the all-connections view."""
import pathlib
import subprocess
from PIL import Image

project = pathlib.Path(__file__).resolve().parents[1] / "v4"
output = project / "bin/Release/net10.0-windows10.0.26100.0/win-x64"
subprocess.run([str(output/"VergeQuality4.exe"),"--preview"],check=True,timeout=18)
for key in ("quick","hover","connections","settings","overview","regions","scores","guard","narrow"):
    im = Image.open(output/(key+'.png')).convert('RGBA')
    bg = Image.new('RGBA',im.size,(242,245,248,255))
    bg.alpha_composite(im)
    bg.save(project/(key+'-sample.png'))
    if key=='hover' and im.size==(368,530):
        # Simulated upload spike, pointer over the active middle button.
        for box in ((143,273,172,311),(198,273,228,311)):
            region=im.crop(box)
            assert region.getcolors(1) and region.getchannel('A').getextrema()==(255,255), ('uneven tile',box)
        assert im.crop((23,255,345,265)).getchannel('A').getbbox() is None, 'graph overflow'
    if key=='quick':
        # Validate both side edges of the transparent XAML content. The outer DWM
        # frame belongs to Windows, so it will not be included by RenderTargetBitmap.
        for x in (0, im.width-1):
            alpha = im.getpixel((x,im.height//4))[3]
            assert alpha==0, ('extra stroke', x, alpha)
    print(key,im.size)
