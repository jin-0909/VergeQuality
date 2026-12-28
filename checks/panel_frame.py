"""Capture only the preview process's quick window, including its DWM frame."""
import ctypes as c
from ctypes import wintypes as w
import pathlib
import subprocess
import time
import sys
from PIL import ImageGrab

user=c.windll.user32
user.SetProcessDpiAwarenessContext(c.c_void_p(-4))
project=pathlib.Path(__file__).resolve().parents[1]/'v4'
exe=project/'bin/Release/net10.0-windows10.0.26100.0/win-x64/VergeQuality4.exe'
dark='--dark' in sys.argv
process=subprocess.Popen([str(exe),'--preview']+(['--dark'] if dark else []))
pid=w.DWORD()
window=0

@c.WINFUNCTYPE(w.BOOL,w.HWND,w.LPARAM)
def find(hwnd,_):
    global window
    user.GetWindowThreadProcessId(hwnd,c.byref(pid))
    if pid.value==process.pid and user.IsWindowVisible(hwnd):
        title=c.create_unicode_buffer(120)
        user.GetWindowTextW(hwnd,title,120)
        if '快捷面板' in title.value:
            window=hwnd
    return True

end=time.monotonic()+12
while not window and time.monotonic()<end and process.poll() is None:
    user.EnumWindows(find,0)
    time.sleep(.025)
assert window, 'preview panel not visible'
time.sleep(.675)
rect=w.RECT()
dwm=c.windll.dwmapi
assert dwm.DwmGetWindowAttribute(window,9,c.byref(rect),c.sizeof(rect))==0
if sys.getwindowsversion().build>=22000:
    corners=c.c_int()
    assert dwm.DwmGetWindowAttribute(window,33,c.byref(corners),c.sizeof(corners))==0
    assert corners.value==2, ('expected DWMWCP_ROUND',corners.value)
user.GetWindowThreadProcessId(window,c.byref(pid))
assert user.IsWindowVisible(window) and pid.value==process.pid
image=ImageGrab.grab((rect.left,rect.top,rect.right,rect.bottom),all_screens=True)
image.save(project/('dark-frame-sample.png' if dark else 'frame-sample.png'))
print('Window',image.size)
width,height=image.size
if width==370:
    assert height==531, ('unexpected frame size',width,height)
    for y in (50,160,335,405,432,473,480):
        x=round(width*y/height)
        band=image.crop((x-3,y,x+4,y+1))
        assert band.getcolors(1), ('diagonal at',x,y,band.getcolors())
assert process.wait(timeout=15)==0
