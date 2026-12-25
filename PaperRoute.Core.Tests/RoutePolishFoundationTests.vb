Imports System
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

<TestClass>
Public Class RoutePolishFoundationTests

    <TestMethod>
    Public Sub RouteNavigation_VersionTargetsVersionHistory()

        Dim waypoint As New ManuscriptRouteWaypoint With {
            .Kind = ManuscriptRouteWaypointKind.Version
        }

        Assert.AreEqual(
            ManuscriptDetailsSection.VersionHistory,
            RouteNavigationService.SectionForWaypoint(
                waypoint
            )
        )

    End Sub


    <TestMethod>
    Public Sub RouteNavigation_SubmissionAndDecisionTargetJournalSubmissions()

        For Each kind As ManuscriptRouteWaypointKind In
            New ManuscriptRouteWaypointKind() {
                ManuscriptRouteWaypointKind.Submission,
                ManuscriptRouteWaypointKind.Decision
            }

            Dim waypoint As New ManuscriptRouteWaypoint With {
                .Kind = kind
            }

            Assert.AreEqual(
                ManuscriptDetailsSection.JournalSubmissions,
                RouteNavigationService.SectionForWaypoint(
                    waypoint
                )
            )

        Next

    End Sub


    <TestMethod>
    Public Sub RouteNavigation_StageAndCurrentStateTargetManuscript()

        For Each kind As ManuscriptRouteWaypointKind In
            New ManuscriptRouteWaypointKind() {
                ManuscriptRouteWaypointKind.Stage,
                ManuscriptRouteWaypointKind.CurrentState,
                ManuscriptRouteWaypointKind.FileDrawer
            }

            Dim waypoint As New ManuscriptRouteWaypoint With {
                .Kind = kind
            }

            Assert.AreEqual(
                ManuscriptDetailsSection.Manuscript,
                RouteNavigationService.SectionForWaypoint(
                    waypoint
                )
            )

        Next

    End Sub

End Class
