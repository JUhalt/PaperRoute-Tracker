Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq

Namespace Services

    ' Which recorded files are programs or scripts, so the researcher is
    ' asked before one is opened (#117). A restored backup or an edited
    ' manuscripts.json can put any path behind an Open button. Moved from the
    ' app's FileOpenService (core stage 2, step 10) unchanged: the same types,
    ' character for character, and the same trimming. The app's
    ' FileOpenService forwards here and keeps its question.
    '
    ' The 1.1 interface runs on Linux and macOS too and asks
    ' AsksBeforeOpening, which adds what those systems' openers (xdg-open and
    ' open) run or install. On Windows it is IsProgramOrScript, unchanged.
    Public NotInheritable Class ProgramFileRule

        ' Types Windows runs as a program or script.
        Private Shared ReadOnly ProgramExtensions As New HashSet(Of String)(
            {
                ".exe", ".com", ".scr", ".pif", ".msi", ".msp",
                ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe",
                ".js", ".jse", ".wsf", ".wsh", ".hta", ".reg",
                ".lnk", ".url", ".cpl", ".jar", ".appx", ".msix"
            },
            StringComparer.OrdinalIgnoreCase
        )

        ' What Linux may run or install, beside the Windows types, which ask
        ' everywhere: a library moves between systems, and Wine opens .exe,
        ' .msi, .lnk, .bat and .url files. Xfce's opener starts a .desktop
        ' file with no execute permission; the package types open in the
        ' system's installer.
        Private Shared ReadOnly LinuxExtensions As New HashSet(Of String)(
            {
                ".desktop", ".appimage", ".run", ".bin", ".jnlp",
                ".sh", ".bash", ".csh", ".ksh", ".zsh",
                ".deb", ".rpm", ".snap", ".flatpak", ".flatpakref", ".flatpakrepo"
            },
            StringComparer.OrdinalIgnoreCase
        )

        ' What macOS may run or install, beside the Windows types: Terminal's
        ' scripts and its settings files, which can hold a command; installers
        ' and disk images; Automator's and AppleScript's files; Python's,
        ' which Python Launcher runs; and location files, the Mac's .url,
        ' which can point at a program.
        Private Shared ReadOnly MacExtensions As New HashSet(Of String)(
            {
                ".app", ".command", ".tool", ".terminal", ".jnlp",
                ".sh", ".bash", ".csh", ".ksh", ".zsh",
                ".py", ".pyw", ".pyc", ".pyo",
                ".pkg", ".mpkg", ".dmg", ".mobileconfig", ".prefpane", ".saver",
                ".workflow", ".action", ".scpt", ".scptd", ".applescript",
                ".fileloc", ".inetloc", ".webloc"
            },
            StringComparer.OrdinalIgnoreCase
        )

        ' Documents macOS opens in their own program whatever their
        ' permissions: FAT and shared drives give every file the execute one.
        ' Only types that can begin as text need a place here. One that begins
        ' as a program or script does (BeginsAsProgram) asks all the same: no
        ' document does, and a Mac with no program for a .bib or a .tex may
        ' take such a file for a Unix executable.
        Private Shared ReadOnly DocumentExtensions As New HashSet(Of String)(
            {
                ".pdf", ".doc", ".docx", ".docm", ".odt", ".rtf", ".txt", ".text", ".md", ".log",
                ".tex", ".bib", ".ris", ".csv", ".tsv", ".xls", ".xlsx", ".xlsm", ".ppt", ".pptx",
                ".html", ".htm", ".xml", ".json", ".yaml", ".yml", ".eml", ".ics", ".vcf",
                ".png", ".jpg", ".jpeg", ".gif", ".tif", ".tiff", ".bmp", ".svg", ".eps", ".ps"
            },
            StringComparer.OrdinalIgnoreCase
        )

        ' How much of a file's start is read: more than a shell looks at.
        Private Const StartLength As Integer = 128


        Private Sub New()
        End Sub


        Public Shared Function IsProgramOrScript(
            filePath As String
        ) As Boolean

            If String.IsNullOrWhiteSpace(filePath) Then
                Return False
            End If

            ' Windows ignores trailing dots and spaces in a name.
            Return ProgramExtensions.Contains(
                Path.GetExtension(
                    filePath.TrimEnd(" "c, "."c)
                )
            )

        End Function


        ' Opens filePath with start, first asking confirm when the file is a
        ' program or script; a No leaves it closed. Errors are the caller's
        ' to show.
        Public Shared Sub Open(
            filePath As String,
            confirm As Func(Of String, Boolean),
            start As Action(Of String)
        )

            If IsProgramOrScript(filePath) AndAlso
               Not confirm(filePath) Then

                Return

            End If

            start(filePath)

        End Sub


        ' Whether the person is asked before the 1.1 interface opens the
        ' file on this system. On Linux and macOS it may read the file's
        ' permissions and its first bytes; it writes nothing.
        Public Shared Function AsksBeforeOpening(
            filePath As String
        ) As Boolean

            Return AsksBeforeOpening(
                filePath,
                If(OperatingSystem.IsWindows(), ProgramFileSystem.Windows,
                   If(OperatingSystem.IsMacOS(), ProgramFileSystem.MacOS, ProgramFileSystem.Linux)),
                AddressOf LinkTarget,
                AddressOf ExecutableStart
            )

        End Function


        ' The same for a system named. linkTarget gives the file a symbolic
        ' link leads to, or Nothing for no link; executableStart the first
        ' bytes of a file with an execute permission, or Nothing for one
        ' without. A file they cannot read asks.
        Friend Shared Function AsksBeforeOpening(
            filePath As String,
            system As ProgramFileSystem,
            linkTarget As Func(Of String, String),
            executableStart As Func(Of String, Byte())
        ) As Boolean

            If IsProgramOrScript(filePath) Then Return True
            If system = ProgramFileSystem.Windows OrElse String.IsNullOrWhiteSpace(filePath) Then Return False
            If IsOwnType(filePath, system) Then Return True

            Try

                Dim target As String = If(linkTarget(filePath), filePath)
                If IsProgramOrScript(target) OrElse IsOwnType(target, system) Then Return True

                Dim start As Byte() = executableStart(target)
                If start Is Nothing Then Return False
                If BeginsAsProgram(start, system) Then Return True

                ' macOS takes a file of no type it knows for a Unix executable
                ' and opens it in Terminal, where the shell runs any text, #!
                ' or not.
                Return system = ProgramFileSystem.MacOS AndAlso
                    Not DocumentExtensions.Contains(Path.GetExtension(target)) AndAlso
                    IsText(start)

            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException

                Return True

            End Try

        End Function


        Private Shared Function IsOwnType(filePath As String, system As ProgramFileSystem) As Boolean
            Return If(system = ProgramFileSystem.MacOS, MacExtensions, LinuxExtensions).Contains(
                Path.GetExtension(filePath.TrimEnd(" "c, "."c)))
        End Function


        ' Whether a file begins as the system's programs do: a script that
        ' names its interpreter (#!), or a compiled program, ELF on Linux and
        ' Mach-O on macOS.
        Private Shared Function BeginsAsProgram(start As Byte(), system As ProgramFileSystem) As Boolean

            If BeginsWith(start, &H23, &H21) Then Return True
            If system = ProgramFileSystem.Linux Then Return BeginsWith(start, &H7F, &H45, &H4C, &H46)

            Return BeginsWith(start, &HCF, &HFA, &HED, &HFE) OrElse
                BeginsWith(start, &HCE, &HFA, &HED, &HFE) OrElse
                BeginsWith(start, &HFE, &HED, &HFA, &HCF) OrElse
                BeginsWith(start, &HFE, &HED, &HFA, &HCE) OrElse
                BeginsWith(start, &HCA, &HFE, &HBA, &HBE) OrElse
                BeginsWith(start, &HCA, &HFE, &HBA, &HBF)

        End Function


        ' A file with a zero byte in its first line is no text, as the shell
        ' sees it.
        Private Shared Function IsText(start As Byte()) As Boolean

            Return start.Length > 0 AndAlso
                Not start.TakeWhile(Function(value) value <> 10).Contains(CByte(0))

        End Function


        Private Shared Function BeginsWith(start As Byte(), ParamArray signature As Byte()) As Boolean
            Return start.Take(signature.Length).SequenceEqual(signature)
        End Function


        Private Shared Function LinkTarget(filePath As String) As String
            Return File.ResolveLinkTarget(filePath, returnFinalTarget:=True)?.FullName
        End Function


        Private Shared Function ExecutableStart(filePath As String) As Byte()

            If OperatingSystem.IsWindows() Then Return Nothing

            Const AnyExecute As UnixFileMode = UnixFileMode.UserExecute Or UnixFileMode.GroupExecute Or UnixFileMode.OtherExecute
            If (File.GetUnixFileMode(filePath) And AnyExecute) = UnixFileMode.None Then Return Nothing

            Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete)
                Dim start(StartLength - 1) As Byte
                Dim read As Integer = stream.Read(start, 0, start.Length)
                Return start.Take(read).ToArray()
            End Using

        End Function


        ' A copy of the types, for the test that pins them (ProgramFileRuleTests).
        Friend Shared Function Extensions() As String()
            Return ProgramExtensions.ToArray()
        End Function

    End Class


    ' The systems ProgramFileRule knows; any other Unix counts as Linux.
    Friend Enum ProgramFileSystem
        Windows
        Linux
        MacOS
    End Enum

End Namespace
