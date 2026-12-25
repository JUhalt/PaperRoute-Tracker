Imports System.IO
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Services

<TestClass>
Public Class StorageEnvironmentTests

    <TestMethod>
    Public Sub DevelopmentProfile_UsesDebuggerByDefault()

        Assert.IsTrue(
            StorageEnvironment.ShouldUseDevelopmentProfile(
                True,
                Nothing
            )
        )

    End Sub


    <TestMethod>
    Public Sub DevelopmentProfile_CanBeForcedByEnvironmentOverride()

        Assert.IsTrue(
            StorageEnvironment.ShouldUseDevelopmentProfile(
                False,
                "true"
            )
        )

        Assert.IsTrue(
            StorageEnvironment.ShouldUseDevelopmentProfile(
                False,
                "1"
            )
        )

    End Sub


    <TestMethod>
    Public Sub StandardProfile_RemainsDefaultOutsideDebugger()

        Assert.IsFalse(
            StorageEnvironment.ShouldUseDevelopmentProfile(
                False,
                Nothing
            )
        )

        Assert.IsFalse(
            StorageEnvironment.ShouldUseDevelopmentProfile(
                False,
                "false"
            )
        )

    End Sub


    ' CorePlatformSetup's guard has teeth: an answer from the default root is counted, and
    ' one from RootOverride is not. The probe's root is a plain string, so
    ' no real folder is named.
    <TestMethod>
    <DoNotParallelize>
    Public Sub TheGuardCountsAnAnswerFromTheDefaultRoot()

        Dim uses As Integer =
            StorageEnvironment.DefaultRootUses

        Dim root As String =
            CreateTemporaryRoot()

        Try

            StorageEnvironment.RootOverride =
                Nothing

            StorageEnvironment.DefaultRootUses =
                0

            Assert.AreEqual(
                "the default",
                StorageEnvironment.ResolveStorageRoot("probe", Function() "the default")
            )

            Assert.AreEqual(
                1,
                StorageEnvironment.DefaultRootUses,
                "The default root answered once."
            )

            StorageEnvironment.RootOverride =
                root

            StorageEnvironment.DefaultRootUses =
                0

            Assert.AreEqual(
                Path.Combine(root, "probe"),
                StorageEnvironment.ResolveStorageRoot("probe", Function() "the default")
            )

            Assert.AreEqual(
                0,
                StorageEnvironment.DefaultRootUses,
                "RootOverride answered instead."
            )

        Finally

            StorageEnvironment.RootOverride =
                Nothing

            StorageEnvironment.DefaultRootUses =
                uses

            DeleteTemporaryRoot(
                root
            )

        End Try

    End Sub

End Class
