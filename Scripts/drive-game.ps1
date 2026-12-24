# Helper for driving the 7DTD sandbox window (focus, screenshot, keys, F1 console, relative mouse). Dot-source: . Scripts\drive-game.ps1
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;using System.Runtime.InteropServices;
public class A{
 [DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);
 [DllImport("user32.dll")]public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")]public static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr extra);
 [DllImport("user32.dll")]public static extern uint MapVirtualKey(uint c,uint t);
 [DllImport("user32.dll")]public static extern void mouse_event(uint f,int dx,int dy,uint d,UIntPtr e);
 [DllImport("user32.dll")]public static extern bool SetCursorPos(int x,int y);
 public struct R{public int L,T,Rt,B;}
 public static void Down(byte vk){keybd_event(vk,(byte)MapVirtualKey(vk,0),0,UIntPtr.Zero);}
 public static void Up(byte vk){keybd_event(vk,(byte)MapVirtualKey(vk,0),2,UIntPtr.Zero);}
 public static void Tap(byte vk){Down(vk);System.Threading.Thread.Sleep(60);Up(vk);System.Threading.Thread.Sleep(60);}
 // relative mouse movement in small steps (what a captured cursor reads)
 public static void Move(int dx,int dy,int steps){for(int i=0;i<steps;i++){mouse_event(1,dx/steps,dy/steps,0,UIntPtr.Zero);System.Threading.Thread.Sleep(15);}}
}
'@
function Get-Game { Get-Process 7DaysToDie -ErrorAction Stop | Select-Object -First 1 }
function Focus-Game { $p = Get-Game; [A]::SetForegroundWindow($p.MainWindowHandle) | Out-Null; Start-Sleep -Milliseconds 700 }
function Shot([string]$name) {
  $p = Get-Game; $r = New-Object A+R; [A]::GetWindowRect($p.MainWindowHandle,[ref]$r) | Out-Null
  $bmp = New-Object Drawing.Bitmap ($r.Rt-$r.L),($r.B-$r.T)
  [Drawing.Graphics]::FromImage($bmp).CopyFromScreen($r.L,$r.T,0,0,$bmp.Size)
  $f = Join-Path $env:TEMP "$name.png"; $bmp.Save($f); $f
}
$script:vk = @{ ' '=0x20; '-'=0xBD; '.'=0xBE; ','=0xBC; '*'=0x6A; '/'=0xBF; ':'=0xBA }
function Type-Text([string]$s) {
  foreach ($c in $s.ToCharArray()) {
    $k = [string]$c
    if ($k -eq '_') { [A]::Down(0x10); [A]::Tap(0xBD); [A]::Up(0x10) }
    elseif ($script:vk.ContainsKey($k)) { [A]::Tap([byte]$script:vk[$k]) }
    elseif ($c -match '[0-9]') { [A]::Tap([byte][char]$c) }
    elseif ($c -match '[A-Za-z]') {
      if ([char]::IsUpper($c)) { [A]::Down(0x10); [A]::Tap([byte][char]$c); [A]::Up(0x10) } else { [A]::Tap([byte][char]::ToUpper($c)) }
    } else { throw "no key for '$c'" }
  }
}
# Run a console command: F1 opens, type, Enter, F1 closes.
function Run-Cmd([string]$cmd) {
  Focus-Game; [A]::Tap(0x70); Start-Sleep -Milliseconds 500
  Type-Text $cmd; [A]::Tap(0x0D); Start-Sleep -Milliseconds 700
  [A]::Tap(0x70); Start-Sleep -Milliseconds 500
}
function Wait-Log([string]$log, [string]$pattern, [int]$sec = 120) {
  for ($i = 0; $i -lt $sec / 3; $i++) { if (Select-String -Path $log -Pattern $pattern -Quiet) { return $true }; Start-Sleep 3 }
  $false
}
# Run a console command without touching the keyboard (preferred: keystrokes can land in the chat or open the map).
# Needs the game launched with: launch-sandbox.ps1 -Extra "-tbmcmdfile=$TbmCmdFile"
$TbmCmdFile = Join-Path $env:TEMP 'tbm-commands.txt'
function Send-Cmd([string]$log, [string]$cmd, [int]$sec = 30) {
  $seen = @(Select-String -Path $log -SimpleMatch -Pattern "Executing command '$cmd'").Count
  Set-Content -Path "$TbmCmdFile.new" -Value $cmd
  Move-Item -Force "$TbmCmdFile.new" $TbmCmdFile
  for ($i = 0; $i -lt $sec; $i++) {
    Start-Sleep 1
    if (@(Select-String -Path $log -SimpleMatch -Pattern "Executing command '$cmd'").Count -gt $seen) { return }
  }
  Remove-Item $TbmCmdFile -ErrorAction SilentlyContinue
  throw "command was not run: $cmd"
}
