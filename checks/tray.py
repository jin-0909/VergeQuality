"""Exercise only the assistant's own window, without sending input to other applications."""
import ctypes as c
import sys
import time
from ctypes import wintypes as w

u=c.WinDLL('user32',use_last_error=True)
pid=int(sys.argv[1])
def windows():
    results={}
    @c.WINFUNCTYPE(w.BOOL,w.HWND,w.LPARAM)
    def add(h,unused):
        v=w.DWORD()
        u.GetWindowThreadProcessId(w.HWND(h),c.byref(v))
        if v.value==pid:
            title=c.create_unicode_buffer(200)
            u.GetWindowTextW(w.HWND(h),title,200)
            if title.value.startswith('Verge 优选'):
                results[title.value]=(h,bool(u.IsWindowVisible(w.HWND(h))))
        return True
    u.EnumWindows(add,0)
    return results
main=windows()['Verge 优选'][0]
for expected in [True,False,True]:
    assert u.PostMessageW(w.HWND(main),0x8294,1,0x202)
    time.sleep(.65)
    current=windows()
    print('tray toggle',current)
    assert current.get('Verge 优选 · 快捷面板',(0,False))[1]==expected
assert u.PostMessageW(w.HWND(main),0x8294,1,0x202)
