Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting

' No text of the core or the platform says a file is deleted that PaperRoute
' in fact moves to the removed folder (#223). A sweep of their source; the
' readers of VB source below serve the other sweeps too. SourceRuleTests in
' PaperRoute.Desktop.Tests sweeps the interface's C# in the same way, and
' each page's own tests hold what its questions say.
<TestClass>
Public Class DeleteQuestionTests

    ' No string literal says a file is staged for deletion:
    ' what PaperRoute no longer needs is moved to the removed folder,
    ' never deleted (ManagedLibraryService.MoveToRemoved).
    <TestMethod>
    Public Sub NoStringSaysAMovedFileIsDeleted()

        Dim found As List(Of String) =
            SourceFiles().
                SelectMany(
                    Function(source)
                        Return StringLiterals(File.ReadAllText(source)).
                            Where(Function(literal) literal.Contains("physical deletion", StringComparison.OrdinalIgnoreCase) OrElse literal.Contains("staged for deletion", StringComparison.OrdinalIgnoreCase)).
                            Select(Function(literal) Path.GetFileName(source) & ": " & literal)
                    End Function).
                ToList()

        Assert.AreEqual(0, found.Count, String.Join(Environment.NewLine, found))

    End Sub


    Friend Shared Function SourceFiles() As List(Of String)

        Dim core As String =
            Path.Combine(TestRepository.Root(), "PaperRoute.Core")

        ' And the systems' own implementations the core asks for (core stage 2).
        Dim platform As String =
            Path.Combine(TestRepository.Root(), "PaperRoute.Platform")

        Return {core, platform}.SelectMany(Function(folder) Directory.GetFiles(folder, "*.vb", SearchOption.AllDirectories)).
            Where(Function(source) Not source.Contains(Path.DirectorySeparatorChar & "obj" & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) AndAlso
                                   Not source.Contains(Path.DirectorySeparatorChar & "bin" & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).
            ToList()

    End Function


    Friend Shared Function StringLiterals(code As String) As List(Of String)

        Return Regex.Matches(WithoutComments(code), """(?:[^""]|"""")*""").
            Select(Function(literal) literal.Value.Substring(1, literal.Length - 2).Replace("""""", """")).
            ToList()

    End Function


    ' The source with every comment blanked, so what a comment says is
    ' never read as code; string literals stay as they are.
    Friend Shared Function WithoutComments(code As String) As String

        Dim result As New StringBuilder(code)
        Dim inString As Boolean = False
        Dim i As Integer = 0

        While i < code.Length

            Dim c As Char = code(i)

            If inString Then
                inString = c <> """"c
            ElseIf c = """"c Then
                inString = True
            ElseIf c = "'"c Then
                While i < code.Length AndAlso code(i) <> ControlChars.Cr AndAlso code(i) <> ControlChars.Lf
                    result(i) = " "c
                    i += 1
                End While
                Continue While
            End If

            i += 1

        End While

        Return result.ToString()

    End Function


    ' The arguments from just after a call's opening parenthesis to its
    ' closing one, split at the commas outside parentheses, braces and
    ' string literals.
    Friend Shared Function TopLevelArguments(code As String, start As Integer) As List(Of String)

        Dim arguments As New List(Of String)()
        Dim current As New StringBuilder()
        Dim depth As Integer = 0
        Dim inString As Boolean = False

        For i As Integer = start To code.Length - 1

            Dim c As Char = code(i)

            If inString Then
                inString = c <> """"c
            ElseIf c = """"c Then
                inString = True
            ElseIf c = "("c OrElse c = "{"c Then
                depth += 1
            ElseIf (c = ")"c OrElse c = "}"c) AndAlso depth > 0 Then
                depth -= 1
            ElseIf c = ")"c Then
                arguments.Add(current.ToString().Trim())
                Return arguments
            ElseIf c = ","c AndAlso depth = 0 Then
                arguments.Add(current.ToString().Trim())
                current.Clear()
                Continue For
            End If

            current.Append(c)

        Next

        Throw New InvalidDataException("A MessageBox.Show call is not closed.")

    End Function

End Class
