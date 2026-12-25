Imports System
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Xml.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Services

' The version a backup or packet manifest records, and the one the
' User-Agent sends, is PaperRoute's own: the app project's Version. The
' services read it from their own assembly, the core, so a core built with
' another version fails here. That the app's own assemblies and every place
' a person reads the version show the same one, and that it orders above
' every 1.0.x release for the updater, is PreviewVersionTests, in
' PaperRoute.Desktop.Tests.
<TestClass>
Public Class VersionSourceTests

    <TestMethod>
    Public Sub ManifestsAndTheUserAgentReportTheAppsVersion()

        Dim version As String =
            ProjectProperty("Version")

        Assert.AreEqual(
            version,
            PacketExportService.AppVersion(),
            "Backup and packet manifests record the app's version."
        )

        Assert.AreEqual(
            "PaperRoute-Tracker/" & version & " (+https://github.com/JUhalt/PaperRoute-Tracker)",
            OnlineAccess.UserAgent(),
            "The User-Agent names the app's version."
        )

    End Sub


    <TestMethod>
    Public Sub TheServicesAssemblyCarriesTheAppsVersionNumbers()

        Dim assemblyVersion As New Version(
            ProjectProperty("AssemblyVersion")
        )

        Dim fileVersion As String =
            ProjectProperty("FileVersion")

        ' The core library and the platform library (core stage 2) carry the
        ' app's numbers.
        For Each owner As Assembly In {GetType(PacketExportService).Assembly, GetType(OnlineAccess).Assembly, GetType(Global.ManuscriptPipeline.Models.Manuscript).Assembly, GetType(WindowsPlatform).Assembly}

            Assert.AreEqual(
                assemblyVersion,
                owner.GetName().Version,
                owner.GetName().Name & " has the app's AssemblyVersion."
            )

            Assert.AreEqual(
                fileVersion,
                owner.GetCustomAttribute(Of AssemblyFileVersionAttribute)().Version,
                owner.GetName().Name & " has the app's FileVersion."
            )

        Next

    End Sub


    ' The app project's own property, where the release workflow reads it.
    Private Shared Function ProjectProperty(
        name As String
    ) As String

        Dim project As XDocument =
            XDocument.Load(
                Path.Combine(
                    TestRepository.Root(),
                    "PaperRoute.Desktop",
                    "PaperRoute.Desktop.csproj"
                )
            )

        Dim value As String =
            project.Descendants(name).Single().Value.Trim()

        Assert.IsFalse(
            String.IsNullOrWhiteSpace(value),
            "PaperRoute.Desktop.csproj sets " & name & "."
        )

        Return value

    End Function

End Class
