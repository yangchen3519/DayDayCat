Option Explicit

Dim shell, files, folder, launcher
Set shell = CreateObject("WScript.Shell")
Set files = CreateObject("Scripting.FileSystemObject")
folder = files.GetParentFolderName(WScript.ScriptFullName)
launcher = files.BuildPath(folder, "DayDayCat.exe")

If Not files.FileExists(launcher) Then
    shell.CurrentDirectory = folder
    If shell.Run("cmd.exe /d /c build.cmd", 0, True) <> 0 Then
        MsgBox "Run build.cmd to see the build error.", 48, "DayDayCat"
        WScript.Quit 1
    End If
End If
shell.Run """" & launcher & """", 1, False
