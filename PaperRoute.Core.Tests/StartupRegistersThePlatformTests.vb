Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Reflection
Imports System.Xml.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline
Imports ManuscriptPipeline.Services

' What the app registers on Windows before anything could read a stored key
' (core stage 2, step 8; risk R4): a program that forgot would show every
' stored key as missing. That the app registers its system's platform before
' everything else that reads or writes is StartupSequenceTests, in
' PaperRoute.Desktop.Tests. The test swaps the registry for a moment, so it
' runs alone, and it returns at once on Linux and macOS.
<TestClass>
<DoNotParallelize>
Public Class StartupRegistersThePlatformTests

    ' Named at step 8 for the key protector; it checks the launcher (step 10)
    ' and the file identity (step 11) too, under the name it has always had.
    <TestMethod>
    Public Sub AfterRegisterTheKeyProtectorIsDpapi()

        If Not OperatingSystem.IsWindows() Then Return

        Dim registeredSecrets As ISecretProtector = PlatformServices.Secrets
        Dim registeredLauncher As ILauncher = PlatformServices.Launcher
        Dim registeredIdentity As IFileIdentity = PlatformServices.FileIdentity

        Try

            ' Stand-ins first, so what follows shows Register itself set each.
            PlatformServices.Secrets = New StandInSecretProtector()
            PlatformServices.Launcher = New StandInLauncher()
            PlatformServices.FileIdentity = New StandInFileIdentity()

            WindowsPlatform.Register()

            Assert.IsInstanceOfType(PlatformServices.Secrets, GetType(DpapiSecretProtector))
            Assert.IsTrue(PlatformServices.Secrets.IsAvailable)
            Assert.IsInstanceOfType(PlatformServices.Launcher, GetType(WindowsLauncher))
            Assert.IsInstanceOfType(PlatformServices.FileIdentity, GetType(WindowsFileIdentity))

        Finally
            PlatformServices.Secrets = registeredSecrets
            PlatformServices.Launcher = registeredLauncher
            PlatformServices.FileIdentity = registeredIdentity
        End Try

    End Sub


    ' Only to move each member off what Register sets; never used.
    Private NotInheritable Class StandInSecretProtector
        Implements ISecretProtector

        Public ReadOnly Property IsAvailable As Boolean Implements ISecretProtector.IsAvailable
            Get
                Return False
            End Get
        End Property

        Public Function Protect(clear As Byte()) As Byte() Implements ISecretProtector.Protect
            Throw New InvalidOperationException("A stand-in keeps no key.")
        End Function

        Public Function Unprotect(stored As Byte()) As Byte() Implements ISecretProtector.Unprotect
            Throw New InvalidOperationException("A stand-in keeps no key.")
        End Function

    End Class


    Private NotInheritable Class StandInLauncher
        Implements ILauncher

        Public Sub OpenLink(address As String) Implements ILauncher.OpenLink
            Throw New InvalidOperationException("A stand-in opens nothing.")
        End Sub

        Public Sub OpenFile(filePath As String) Implements ILauncher.OpenFile
            Throw New InvalidOperationException("A stand-in opens nothing.")
        End Sub

    End Class


    Private NotInheritable Class StandInFileIdentity
        Implements IFileIdentity

        Public Function Identify(filePath As String) As String Implements IFileIdentity.Identify
            Throw New InvalidOperationException("A stand-in knows no file.")
        End Function

    End Class


    ' The Windows code stays out of the core: the core references neither
    ' the platform library nor the DPAPI package, which moved there.
    <TestMethod>
    Public Sub TheCoreNeverReferencesThePlatform()

        Dim root As String = TestRepository.Root()
        Dim core As XDocument = XDocument.Load(Path.Combine(root, "PaperRoute.Core", "PaperRoute.Core.vbproj"))
        Dim platform As XDocument = XDocument.Load(Path.Combine(root, "PaperRoute.Platform", "PaperRoute.Platform.vbproj"))

        Assert.IsFalse(core.Descendants("ProjectReference").Any(), "PaperRoute.Core references no project.")
        Assert.IsFalse(core.Descendants("PackageReference").Any(Function(item) CStr(item.Attribute("Include")) = "System.Security.Cryptography.ProtectedData"))
        Assert.AreEqual("10.0.0",
            CStr(platform.Descendants("PackageReference").Single(Function(item) CStr(item.Attribute("Include")) = "System.Security.Cryptography.ProtectedData").Attribute("Version")),
            "The DPAPI package moved at the version the core had.")

        Assert.IsFalse(
            GetType(ProtectedKeyStore).Assembly.GetReferencedAssemblies().Any(
                Function(name) name.Name = "PaperRoute.Platform" OrElse name.Name = "System.Security.Cryptography.ProtectedData"),
            "PaperRoute.Core.dll loads neither the platform library nor DPAPI.")

        Assert.AreEqual("PaperRoute.Platform", GetType(DpapiSecretProtector).Assembly.GetName().Name)
        Assert.AreEqual("PaperRoute.Platform", GetType(WindowsPlatform).Assembly.GetName().Name)

    End Sub

End Class
