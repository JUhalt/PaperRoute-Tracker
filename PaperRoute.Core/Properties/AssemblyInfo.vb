Imports System.Runtime.CompilerServices

' Test projects only. What the interface uses of the core is Public, so no
' program that ships depends on a friend grant (CoreGrantTests,
' NoFriendUseIsLeftForRelease in PaperRoute.Desktop.Tests).
<Assembly: InternalsVisibleTo("PaperRoute.Core.Tests")>
<Assembly: InternalsVisibleTo("PaperRoute.Desktop.Tests")>
<Assembly: InternalsVisibleTo("PaperRoute.TestFixtures")>
