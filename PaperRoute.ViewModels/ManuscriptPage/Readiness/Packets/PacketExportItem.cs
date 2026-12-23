using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// One file of the export panel (#428, build 13, PACKETCHECK), as a row of
// 1.0.x's file list (PacketExportForm.vb, UpdateGridRow): whether it goes in,
// its name and label in the package, which the person may change, its role,
// size, fingerprint and hidden information. A file that can't be included
// is locked. The name typed stays as typed until the edit ends, then shows
// as the package will write it, cleaned and numbered.
public sealed class PacketExportItem : ObservableObject
{
    private readonly PacketExportPanel _panel;
    private readonly PacketExportRow _row;
    private string _name = string.Empty;
    private string _label = string.Empty;
    private string? _nameBefore;
    private string? _labelBefore;

    internal PacketExportItem(PacketExportPanel panel, PacketExportRow row)
    {
        _panel = panel;
        _row = row;
        Show();
    }

    public bool IsIncluded
    {
        get => _row.Include;
        set
        {
            if (CanEdit && _row.Include != value)
            {
                _row.Include = value;
                _panel.FileChanged();
            }

            OnPropertyChanged();
        }
    }

    public string Name
    {
        get => _name;
        set
        {
            string typed = value ?? string.Empty;
            if (CanEdit && !string.Equals(_name, typed, StringComparison.Ordinal))
            {
                _nameBefore ??= _row.RequestedName;
                _name = typed;
                _row.RequestedName = typed;
                _panel.FileChanged(this);
            }

            OnPropertyChanged();
        }
    }

    public string Label
    {
        get => _label;
        set
        {
            string typed = value ?? string.Empty;
            if (CanEdit && !string.Equals(_label, typed, StringComparison.Ordinal))
            {
                _labelBefore ??= _row.Label;
                _label = typed;
                _row.Label = typed.Trim();
                _panel.FileChanged(this);
            }

            OnPropertyChanged();
        }
    }

    public string RoleText => _row.RoleName;

    public string SizeText => PacketExportTexts.Size(_row);

    public string FingerprintText => PacketExportTexts.Fingerprint(_row);

    public string HiddenText => PacketExportTexts.Hidden(_row);

    // Why the file starts unchecked or can't be included.
    public string Note => _row.Note;

    // The words say it; the colour only repeats it.
    public bool HasChanged => _row.Fingerprint == PacketExportFingerprint.Changed;

    public bool IsLost => _row.Fingerprint is PacketExportFingerprint.Missing or PacketExportFingerprint.Unreadable;

    public bool HasFindings => _row.Hidden is { HasFindings: true };

    public bool CanEdit => _row.CanInclude && _panel.IsIdle;

    // The names of the row's three controls, which say whose they are.
    public string IncludeName => PacketExportTexts.Include + ", " + _row.Description();

    public string NameName => PacketExportTexts.NameLabel + ", " + _row.Description();

    public string LabelName => PacketExportTexts.LabelLabel + ", " + _row.Description();

    // A name or label is being typed.
    public bool IsTyped => _nameBefore is not null || _labelBefore is not null;

    // The keyboard left the box, or Enter: the row as the package has it.
    public void EndEdit()
    {
        _nameBefore = null;
        _labelBefore = null;
        Show();
    }

    // Esc in a box with something typed: back to what it was.
    public void CancelEdit()
    {
        _row.RequestedName = _nameBefore ?? _row.RequestedName;
        _row.Label = _labelBefore ?? _row.Label;
        _nameBefore = null;
        _labelBefore = null;
        _panel.FileChanged();
    }

    internal void Show()
    {
        if (_nameBefore is null)
        {
            _name = _row.Fingerprint == PacketExportFingerprint.NoFile ? PacketExportTexts.NoFile : _row.OutputName;
        }

        if (_labelBefore is null)
        {
            _label = _row.Label;
        }

        OnPropertyChanged(string.Empty);
    }
}
