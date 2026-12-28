"""Render synthetic WinUI data and check the appearance of the all-connections view."""
import pathlib
import subprocess
from PIL import Image

project = pathlib.Path(__file__).resolve().parents[1] / "v4"
output = project / "bin/Release/net10.0-windows10.0.26100.0/win-x64"
subprocess.run([str(output/"VergeQuality4.exe"),"--preview"],check=True,timeout=18)
for key in ("quick","hover","connections","settings","overview","regions","scores","guard","narrow","subscriptions","feeds","diagnostics"):
    im = Image.open(output/(key+'.png')).convert('RGBA')
    bg = Image.new('RGBA',im.size,(242,245,248,255))
    bg.alpha_composite(im)
    bg.save(project/(key+'-sample.png'))
    if key=='hover' and im.size==(368,530):
        # Simulated upload spike, pointer over the active middle button.
        for box in ((143,273,172,311),(198,273,228,311)):
            region=im.crop(box)
            assert region.getcolors(1) and region.getchannel('A').getextrema()==(255,255), ('uneven tile',box)
        assert im.crop((23,255,345,265)).getcolors(1), 'graph overflow'
    if key=='quick':
        # DWM draws the frame. The app uses a seamless opaque client area by default.
        assert im.getchannel('A').getextrema()==(255,255), 'non-opaque panel'
        for x in (0, im.width-1):
            assert im.getpixel((x,im.height//4))==im.getpixel((abs(x-6),im.height//4)), 'extra stroke'
    print(key,im.size)
