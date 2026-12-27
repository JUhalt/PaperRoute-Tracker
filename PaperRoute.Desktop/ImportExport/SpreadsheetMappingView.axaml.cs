using Avalonia.Controls;

namespace PaperRoute.Desktop.ImportExport;

// Map Spreadsheet Columns, the input part of Import Spreadsheet (#434, build
// 19, IMPORTSHEET). Everything it shows is bound to the SpreadsheetMapping.
public partial class SpreadsheetMappingView : UserControl
{
    public SpreadsheetMappingView()
    {
        InitializeComponent();
    }
}
