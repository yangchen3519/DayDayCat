Option Explicit

Dim shell, files, launcher
Set shell = CreateObject("WScript.Shell")
Set files = CreateObject("Scripting.FileSystemObject")
launcher = """" & files.BuildPath(files.GetParentFolderName(WScript.ScriptFullName), "daydayup.pyw") & """"

On Error Resume Next
shell.Run "pythonw.exe " & launcher, 0, False
If Err.Number <> 0 Then
    Err.Clear
    shell.Run "pyw.exe -3 " & launcher, 0, False
End If
If Err.Number <> 0 Then
    MsgBox "DayDayUP requires Python 3.10 or newer. Install Python for Windows and enable its launcher.", 48, "DayDayUP"
End If
