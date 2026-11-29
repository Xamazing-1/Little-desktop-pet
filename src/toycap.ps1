param([int]$ProcId, [string]$Dir, [int]$Count = 8, [int]$GapMs = 250, [string]$Title = "小小桌宠")
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class PW2 {
  [DllImport("user32.dll")] public static extern IntPtr GetTopWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint c);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
  public struct R { public int L, T, Rt, B; }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public static IntPtr Find(int targetPid, string title) {
    IntPtr top = GetTopWindow(IntPtr.Zero);
    int n = 0;
    while (top != IntPtr.Zero && n++ < 4000) {
      int pid; GetWindowThreadProcessId(top, out pid);
      if (pid == targetPid) {
        StringBuilder t = new StringBuilder(256); GetWindowText(top, t, 256);
        if (t.ToString() == title) return top;
      }
      top = GetWindow(top, 2);
    }
    return IntPtr.Zero;
  }
}
'@
[PW2]::SetProcessDPIAware() | Out-Null
New-Item -ItemType Directory -Force -Path $Dir | Out-Null
for ($i = 0; $i -lt $Count; $i++) {
  $h = [PW2]::Find($ProcId, $Title)
  if ($h -eq [IntPtr]::Zero) { "shot $i : window not found"; Start-Sleep -Milliseconds $GapMs; continue }
  $r = New-Object PW2+R
  [PW2]::GetWindowRect($h, [ref]$r) | Out-Null
  $w = $r.Rt - $r.L; $hh = $r.B - $r.T
  if ($w -le 0 -or $hh -le 0) { "shot $i : bad rect"; Start-Sleep -Milliseconds $GapMs; continue }
  $bmp = New-Object System.Drawing.Bitmap $w, $hh
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $hdc = $g.GetHdc()
  [PW2]::PrintWindow($h, $hdc, 2) | Out-Null
  $g.ReleaseHdc($hdc); $g.Dispose()
  $bmp.Save((Join-Path $Dir ("c{0:D2}.png" -f $i)), [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  "shot $i ${w}x${hh}"
  Start-Sleep -Milliseconds $GapMs
}
