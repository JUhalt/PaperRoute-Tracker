using PaperRoute.Desktop.Help;
using PaperRoute.ViewModels.Help;

namespace PaperRoute.Desktop.Tests.Help;

// The Help panel's target surface (TargetSurfaceCatalog): a page that has
// one of everything the guide uses, reached by a search, so Back is on and
// the line says which match is shown. Its words are the test's own, so a page
// of the guide can change without changing what the sweeps see.
internal static class HelpSurfaces
{
    private static readonly Guide s_guide = new(new Dictionary<string, string>
    {
        [Guide.IndexFile] = "- [One of each](sample.md)\n",
        ["sample.md"] = """
            ## One of each

            A paragraph with **bold** words, `code` and a [link to a topic](sample.md) inside its line, long enough to go on to a second line.

            ### A part

            - The first item.
            - The second, with a [link](sample.md#a-part).
              - One set in under it.

            1. A numbered item.
            2. Another.

            #### A smaller part

            | Column | What it shows |
            | --- | --- |
            | Title | The manuscript's **title**. |
            | Stage | Its current stage. |

            > An example of what a person types.

            ```
            A line of code
            ```
            """,
    });

    public static HelpPanelView Open()
    {
        var panel = new HelpPanelViewModel(() => s_guide, _ => Task.FromResult(false));
        panel.Open(HelpPlaces.Contents);
        panel.FindText = "stage";
        panel.FindNextCommand.Execute(null);
        return new HelpPanelView { DataContext = panel };
    }
}
