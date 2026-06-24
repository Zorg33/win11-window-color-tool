' Launches DarkScroll.exe with no visible console window (window style 0).
' Used for auto-start at logon so the watcher runs silently in the background.
Dim sh, here
Set sh = CreateObject("WScript.Shell")
here = Left(WScript.ScriptFullName, InStrRev(WScript.ScriptFullName, "\"))
sh.Run """" & here & "DarkScroll.exe""", 0, False
