using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.ViewModels.Settings.OnlineAndAssistant;

// The Settings page's Online services and AI assistant tabs (#435, build 20,
// SETTINGSONLINE): today's two cards of Preferences (SettingsForm.vb:744-924
// and :926-1160), in today's words. One object holds both, as today's window
// did, because each reads the other: Work offline stops the assistant and
// Test Connection, and the assistant's choice says which of its two services
// is on in the list of services.
//
// It is part of the page's one copy of the settings: Fill reads the settings
// into it, ApplyTo writes it into them for the page's one Save, and Edited
// tells the page the copy changed. A key added or removed waits for that
// Save, as today's did (KeyRow): the settings are saved first, and only then
// is the key store changed (WriteKeysAsync). Nothing here goes online but
// Test Connection, through the core's own connection test and the gate.
public sealed partial class OnlineSettingsViewModel : ObservableObject
{
    // Online services (SettingsForm.vb:794-886).
    public const string OnlineTitle = "Online services";
    public const string OnlineIntro = "PaperRoute works without the internet. These services are used only for the features listed, and each sends only what's shown here.";
    public const string UnreadableText = "PaperRoute couldn't read your saved settings, so Work offline is on. Review these choices, then choose Save.";
    public const string WorkOfflineText = "Work offline";
    public const string WorkOfflineHelp = "Stops every service below, update checks included. Your choices below are kept for when you turn it off.";
    public const string NewServicesText = "A service added in a later version starts on and appears here, with what it sends.";
    public const string OpenAlexKeyLabel = "OpenAlex key";
    public const string OpenAlexKeyHelp = "Optional, for PaperRoute's OpenAlex features. A free key raises OpenAlex's daily allowance. It's kept encrypted on this computer, never in backups or exports, and sent only to api.openalex.org.";

    // AI assistant (:988-1128).
    public const string AssistantTitle = "AI assistant";
    public const string TurnOnText = "Turn on the AI assistant";
    public const string AssistantIntro = "Off until you turn it on. Each window shows what it will send before sending, and nothing changes until you accept a suggestion.";
    public const string AssistantOfflineText = "Work offline is on, so the assistant can't be used until you turn it off.";
    public const string ClaudeChoiceText = "Claude (Anthropic), with your own key";
    public const string ModelLabel = "Model";
    public const string ClaudeModelName = "Claude model";
    public const string ClaudeModelsName = "Claude models to choose from";
    public const string ClaudeKeyLabel = "Claude key";
    public const string GetAKeyText = "Get a key from Anthropic";
    public const string ServerChoiceText = "Another server, or a model on this computer (OpenAI-compatible)";
    public const string AddressLabel = "Address";
    public const string ServerAddressName = "Server address";
    public const string AddressExample = "http://localhost:11434/v1";
    public const string ServerModelName = "Server model";
    public const string ServerModelExample = "llama3.1";
    public const string ServerKeyLabel = "Server key (optional)";
    public const string TestConnectionText = "Test Connection";
    public const string TestingText = "Testing the connection...";
    public const string NeedsClaudeKeyText = "Add your Claude key to test the connection.";
    public const string NoClaudeModelText = "Enter a Claude model, such as claude-opus-5-5. Nothing was sent.";
    public const string NoClaudeKeyText = "Add your Claude key first. Nothing was sent.";
    public const string ForgetText = "Forget Don't Ask Again Choices";
    public const string WillForgetText = "Will be forgotten when you save.";
    public const string AsksEveryTimeText = "PaperRoute asks every time before sending to a service elsewhere.";

    // The links to the guide under each card (:889-900, 1144-1155).
    public const string WhatIsSentText = "What PaperRoute sends, and when";
    public const string WhatTheAssistantSendsText = "What the AI assistant sends";

    // What the address box says (EndpointCheck, :1313-1334).
    public const string OnThisComputerText = "On this computer: nothing leaves it.";
    public const string ElsewhereText = "Elsewhere, over https.";
    public const string HttpOnlyHereText = "http works only for a server on this computer. Use https for a server elsewhere.";
    public const string EnterAddressText = "Enter the server's address, such as http://localhost:11434/v1.";

    // What Save refuses (AssistantChoicesAreUsable, :1590-1611).
    public const string EnterServerModelText = "Enter the model the server should use, such as llama3.1.";
    public const string EnterClaudeModelText = "Enter a Claude model, such as claude-opus-5-5.";
    public const string AddressOrNoKeyText = "Enter the server's address, or remove the server key, before saving.";

    // The fields a refused save names (the view gives one the keyboard).
    public const string EndpointId = "Settings.Assistant.Endpoint";
    public const string EndpointModelId = "Settings.Assistant.EndpointModel";
    public const string ClaudeModelId = "Settings.Assistant.ClaudeModel";

    // Today's models to choose from until a test lists the account's own
    // (ClaudeModels, :78).
    private static readonly string[] s_claudeModels = ["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-4-5"];

    // Set while the copy is filled, so filling it is no edit.
    private bool _filling;

    // The address the stored server key was added for (the key store's).
    private string _endpointKeyOrigin = string.Empty;

    // The key store has been read: until then a row that says "Not added"
    // only means that nothing is known yet.
    private bool _storedKnown;

    // The Don't Ask Again choices saved, and whether Save forgets them.
    private int _confirmedUses;
    private bool _forgetChoices;

    // A library that cannot save its settings changes no key.
    private bool _mayChangeKeys = true;

    // What the result line is for (TestSetup), the test running, and a
    // number that changes whenever the setup does.
    private string _testedSetup = string.Empty;
    private CancellationTokenSource? _testCancellation;
    private int _testGeneration;
    private bool _canTest;

    [ObservableProperty]
    private bool _workOffline;

    // The settings file could not be read, so Work offline is on until the
    // settings are saved (:798-808).
    [ObservableProperty]
    private bool _settingsWereUnreadable;

    [ObservableProperty]
    private bool _assistantEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsClaude))]
    [NotifyPropertyChangedFor(nameof(IsCompatible))]
    private AssistantProvider _provider;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListedClaudeModel))]
    private string _claudeModel = s_claudeModels[0];

    [ObservableProperty]
    private string _endpoint = string.Empty;

    [ObservableProperty]
    private string _endpointModel = string.Empty;

    // What the address box says about the address typed, and whether it is
    // a problem to show in the warning colour (:1273-1278).
    [ObservableProperty]
    private string _endpointCheckText = EnterAddressText;

    [ObservableProperty]
    private bool _endpointCheckIsProblem;

    // The line under Test Connection: what a test sends.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWhatTestSends))]
    private string _whatTestSends = string.Empty;

    // What the last test found; empty once the setup changes.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTestResult))]
    private string _testResult = string.Empty;

    // The result is a warning (today's warning colour).
    [ObservableProperty]
    private bool _testResultIsWarning;

    [ObservableProperty]
    private bool _isTesting;

    [ObservableProperty]
    private string _choicesText = AsksEveryTimeText;

    // Why nothing changed here is saved now: the read-only line or the busy
    // line (LibraryWrites); empty when the settings can be saved.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWhyNot))]
    private string _whyNot = string.Empty;

    public OnlineSettingsViewModel()
    {
        bool windows = OperatingSystem.IsWindows();
        Services = [.. OnlineServiceCatalog.Services.Select(service => new OnlineServiceRow(service))];
        foreach (OnlineServiceRow row in Services)
        {
            row.PropertyChanged += OnServiceChanged;
        }

        OpenAlexKey = new KeyRowViewModel(StoredKeys.OpenAlex, KeyWords.OpenAlex(windows), "Settings.OpenAlexKey");
        ClaudeKey = new KeyRowViewModel(StoredKeys.Claude, KeyWords.Claude(windows), "Settings.ClaudeKey");
        ServerKey = new KeyRowViewModel(StoredKeys.Server, KeyWords.Server(windows), "Settings.ServerKey");
        Keys = [OpenAlexKey, ClaudeKey, ServerKey];
        foreach (KeyRowViewModel key in Keys)
        {
            key.Edited += (_, _) => Changed();
        }

        ClaudeModels = [.. s_claudeModels];
        Refresh();
    }

    // Raised when the person changes anything that Save writes.
    public event EventHandler? Edited;

    // One of the two links to the guide was chosen: the page opens Help there
    // (#435, build 20, HELP).
    public event EventHandler<Help.HelpPlace>? HelpAsked;

    [RelayCommand]
    private void ShowWhatIsSent() => HelpAsked?.Invoke(this, Help.HelpPlaces.SettingsOnline);

    [RelayCommand]
    private void ShowWhatTheAssistantSends() => HelpAsked?.Invoke(this, Help.HelpPlaces.SettingsAssistant);

    // Every online service, in the catalog's order.
    public IReadOnlyList<OnlineServiceRow> Services { get; }

    public KeyRowViewModel OpenAlexKey { get; }

    public KeyRowViewModel ClaudeKey { get; }

    public KeyRowViewModel ServerKey { get; }

    public IReadOnlyList<KeyRowViewModel> Keys { get; }

    // The names in the list beside the Claude model box: today's three, then
    // the account's own once a test has listed them.
    public ObservableCollection<string> ClaudeModels { get; }

    // The listed name that is the model typed, or none; choosing a name
    // types it into the box.
    public string? ListedClaudeModel
    {
        get => ClaudeModels.FirstOrDefault(name => string.Equals(name, ClaudeModel.Trim(), StringComparison.Ordinal));
        set
        {
            if (!string.IsNullOrEmpty(value) && !string.Equals(value, ClaudeModel, StringComparison.Ordinal))
            {
                ClaudeModel = value;
            }
        }
    }

    public bool IsClaude
    {
        get => Provider == AssistantProvider.Claude;
        set
        {
            if (value)
            {
                Provider = AssistantProvider.Claude;
            }
        }
    }

    public bool IsCompatible
    {
        get => Provider == AssistantProvider.Compatible;
        set
        {
            if (value)
            {
                Provider = AssistantProvider.Compatible;
            }
        }
    }

    // Where the assistant runs can be chosen once it is turned on
    // (RefreshAssistantState, :1262-1271).
    public bool ChoiceEnabled => AssistantEnabled;

    // A section in use: its fields and buttons are on.
    public bool ClaudeActive => AssistantEnabled && IsClaude;

    public bool ServerActive => AssistantEnabled && IsCompatible;

    // General's "Check for updates when PaperRoute starts" can be changed
    // unless Work offline is ticked or the update check is turned off
    // (RefreshOnlineState, :1247-1260).
    public bool AutomaticChecksAllowed =>
        !WorkOffline && Services.First(row => row.Id == OnlineServiceCatalog.Updates).IsOn;

    public bool HasWhatTestSends => WhatTestSends.Length > 0;

    public bool HasTestResult => TestResult.Length > 0;

    public bool HasWhyNot => WhyNot.Length > 0;

    // The page's library may be written to (keys change only then), and what
    // the tabs say when it may not, or not now.
    internal void ShowWrites(bool mayChangeKeys, string whyNot)
    {
        _mayChangeKeys = mayChangeKeys;
        WhyNot = whyNot ?? string.Empty;
        Refresh();
    }

    // What the key store holds, as last read.
    internal void ShowStored(StoredKeyStates states)
    {
        ArgumentNullException.ThrowIfNull(states);
        _storedKnown = true;
        _endpointKeyOrigin = states.ServerOrigin ?? string.Empty;
        OpenAlexKey.ShowStored(states.OpenAlex, states.OpenAlexUnread);
        ClaudeKey.ShowStored(states.Claude, states.ClaudeUnread);
        ServerKey.ShowStored(states.Server, states.ServerUnread);
        Refresh();
    }

    // Gives each key row the window's launcher, unless a test gave one.
    public void GiveLinks(IOpenActions links)
    {
        ArgumentNullException.ThrowIfNull(links);
        foreach (KeyRowViewModel key in Keys)
        {
            key.Links ??= links;
        }
    }

    // Work offline as the gate holds it now, after the rail's Work Offline
    // changed it while the page shows: the copy follows, and it is no edit.
    internal void FollowWorkOffline(bool workOffline)
    {
        _filling = true;
        try
        {
            WorkOffline = workOffline;
        }
        finally
        {
            _filling = false;
        }

        Refresh();
    }

    // LoadValues (:1845-1871). A change that waited for Save is dropped.
    // keepKeys: after a save, when WriteKeysAsync has settled the rows; a key
    // the store could not keep still waits then.
    internal void Fill(AppSettings settings, bool keepKeys = false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        OnlineServicesSettings online = settings.OnlineServices ?? new OnlineServicesSettings();
        AssistantSettings assistant = online.Assistant ?? new AssistantSettings();
        List<string> turnedOff = online.TurnedOff ?? [];
        _filling = true;
        try
        {
            WorkOffline = online.WorkOffline;
            foreach (OnlineServiceRow row in Services)
            {
                row.IsOn = !row.HasSwitch || !turnedOff.Contains(row.Id);
            }

            AssistantEnabled = assistant.Enabled;
            Provider = assistant.Provider == AssistantProvider.Compatible ? AssistantProvider.Compatible : AssistantProvider.Claude;
            ClaudeModel = string.IsNullOrWhiteSpace(assistant.ClaudeModel) ? s_claudeModels[0] : assistant.ClaudeModel.Trim();
            Endpoint = assistant.Endpoint ?? string.Empty;
            EndpointModel = assistant.EndpointModel ?? string.Empty;
            _confirmedUses = (assistant.ConfirmedUses ?? []).Count(use => !string.IsNullOrWhiteSpace(use));
            _forgetChoices = false;
            foreach (KeyRowViewModel key in Keys)
            {
                if (keepKeys)
                {
                    key.CloseEmptyEntry();
                }
                else
                {
                    key.DropChange();
                }
            }
        }
        finally
        {
            _filling = false;
        }

        Refresh();
    }

    // ApplyTo (:1943-1970). A service this version does not know stays
    // turned off, as the file had it; the server key's address is the one
    // set when a key was added for it, and none when no key will be kept
    // (not before the key store has been read: one may be stored).
    internal void ApplyTo(AppSettings target)
    {
        ArgumentNullException.ThrowIfNull(target);
        OnlineServicesSettings online = target.OnlineServices ??= new OnlineServicesSettings();
        HashSet<string> known = [.. Services.Select(row => row.Id)];
        List<string> turnedOff = [.. (online.TurnedOff ?? []).Where(id => !known.Contains((id ?? string.Empty).Trim()))];
        turnedOff.AddRange(Services.Where(row => row.HasSwitch && !row.IsOn).Select(row => row.Id));
        online.TurnedOff = turnedOff;
        online.WorkOffline = WorkOffline;

        AssistantSettings assistant = online.Assistant ??= new AssistantSettings();
        ApplyAssistantTo(assistant);
        if (ServerKey.PendingKey is not null)
        {
            assistant.EndpointKeyOrigin = OnlineAccess.OriginOf(OnlineAccess.ParseAssistantEndpoint(assistant.Endpoint));
        }
        else if (_storedKnown && !ServerKey.HasKeyToRemove)
        {
            assistant.EndpointKeyOrigin = string.Empty;
        }

        if (_forgetChoices)
        {
            assistant.ConfirmedUses = [];
        }
    }

    // What Save refuses, with the field it names; null when the assistant's
    // choices can be saved (AssistantChoicesAreUsable, :1590-1611): only an
    // assistant PaperRoute can use is saved as turned on.
    internal (string Message, string FieldId)? Problem()
    {
        Uri? endpoint = OnlineAccess.ParseAssistantEndpoint(Endpoint);
        if (ServerActive)
        {
            if (endpoint is null)
            {
                return (EndpointCheck(Endpoint).Message, EndpointId);
            }

            if (EndpointModel.Trim().Length == 0)
            {
                return (EnterServerModelText, EndpointModelId);
            }
        }

        if (ClaudeActive && !IsUsableClaudeModel(ClaudeModelText()))
        {
            return (EnterClaudeModelText, ClaudeModelId);
        }

        if (ServerKey.PendingKey is not null && endpoint is null)
        {
            return (AddressOrNoKeyText, EndpointId);
        }

        return null;
    }

    // A key typed in an open panel that Save cannot take as Add Key would:
    // what to say, its box, and the tab it is on. Null when there is none.
    internal (string Message, string FieldId, SettingsTabKey Tab)? TypedKeyProblem() =>
        Keys.FirstOrDefault(row => row.HasTypedKey && !row.CanTakeTyped) is { } row
            ? ("The " + row.Words.DisplayName + " key you typed can't be added. Correct it, or choose Cancel under it, then save.",
                row.BoxId,
                ReferenceEquals(row, OpenAlexKey) ? SettingsTabKey.OnlineServices : SettingsTabKey.AiAssistant)
            : null;

    // Save takes each key typed and not added yet, as Add Key would.
    internal void TakeTypedKeys()
    {
        foreach (KeyRowViewModel row in Keys.Where(row => row.HasTypedKey))
        {
            row.TakeTyped();
        }
    }

    // A key still waits for a save.
    internal bool HasKeysWaiting => Keys.Any(row => row.HasPendingKey);

    // The keys a save adds or removes, as the rows stand when the settings
    // are written: what the person changes while the save runs is not in it.
    internal IReadOnlyList<KeyChange> KeyChanges() =>
        [.. Keys.Where(row => row.HasPendingKey || row.WillRemove).Select(row => new KeyChange(row, row.PendingKey, row.Edits))];

    // After the settings were saved (SaveSettings, :2036-2068): each key
    // added goes to the key store, each key removed leaves it, and the rows
    // show what the store then holds. Returns one sentence for each key that
    // could not be changed, today's, with "settings" for "preferences". A
    // key the store could not keep still waits for the next Save: today's
    // window closed on it, but the page stays, and a locked keyring asks for
    // another try. Never throws; a sentence never holds a key.
    internal async Task<IReadOnlyList<string>> WriteKeysAsync(IStoredKeys keys, AppSettings saved, IReadOnlyList<KeyChange> changes)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(changes);
        var failures = new List<string>();
        foreach ((KeyRowViewModel row, string? pending, int edits) in changes)
        {
            bool done = true;
            try
            {
                if (pending is not null && ReferenceEquals(row, ServerKey))
                {
                    await keys.KeepForAsync(row.Name, saved.OnlineServices?.Assistant?.EndpointKeyOrigin ?? string.Empty, pending);
                }
                else if (pending is not null)
                {
                    await keys.KeepAsync(row.Name, pending);
                }
                else
                {
                    await keys.RemoveAsync(row.Name);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                done = pending is null;
                failures.Add("PaperRoute saved your settings, but couldn't " + (pending is not null ? "add" : "remove") + " the " + row.Words.DisplayName + " key. " + ex.Message);
            }

            if (done)
            {
                row.ChangeDone(edits);
            }
        }

        if (changes.Count > 0)
        {
            StoredKeyStates states;
            try
            {
                states = await keys.ReadAsync();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                states = StoredKeyStates.None;
            }

            ShowStored(states);
        }

        return failures;
    }

    // What the address box says about the address typed (:1313-1334).
    public static (string Message, bool Usable) EndpointCheck(string? text)
    {
        if (OnlineAccess.ParseAssistantEndpoint(text) is { } parsed)
        {
            return parsed.IsLoopback ? (OnThisComputerText, true) : (ElsewhereText, true);
        }

        if (Uri.TryCreate((text ?? string.Empty).Trim(), UriKind.Absolute, out Uri? typed) &&
            typed.Scheme == Uri.UriSchemeHttp && !typed.IsLoopback)
        {
            return (HttpOnlyHereText, false);
        }

        return (EnterAddressText, false);
    }

    // Forget Don't Ask Again Choices (:1130-1137): forgotten on Save.
    [RelayCommand(CanExecute = nameof(CanForgetChoices))]
    private void ForgetChoices()
    {
        _forgetChoices = true;
        Changed();
    }

    private bool CanForgetChoices() => _confirmedUses > 0 && !_forgetChoices;

    // Get a key from Anthropic (:1036-1045): the Claude key's own page.
    [RelayCommand]
    private Task GetAKeyAsync() => ClaudeKey.OpenKeyPageCommand.ExecuteAsync(null);

    // Test Connection (TestConnectionAsync, :1429-1490): tries the setup as
    // typed, keys not yet saved included, through the gate. Nothing is
    // stored or saved; the line under the button says what is sent, and it
    // is never the person's text. Never throws.
    [RelayCommand(CanExecute = nameof(CanTestConnection))]
    private async Task TestConnectionAsync()
    {
        if (_testCancellation is not null || WorkOffline)
        {
            return;
        }

        AssistantConnection? connection = FormConnection();
        if (connection is null)
        {
            return;
        }

        bool claude = connection.Provider == AssistantProvider.Claude;
        KeyRowViewModel row = claude ? ClaudeKey : ServerKey;
        if (claude && !IsUsableClaudeModel(ClaudeModelText()))
        {
            ShowTestResult(NoClaudeModelText, warning: true);
            return;
        }

        if (claude && !row.WillHaveKey)
        {
            ShowTestResult(NoClaudeKeyText, warning: false);
            return;
        }

        var trial = new AssistantTrial
        {
            Connection = connection,
            PendingKey = row.PendingKey,
            UseStoredKey = row.WillHaveKey && row.PendingKey is null,
        };
        int generation = _testGeneration;
        var cancellation = new CancellationTokenSource();
        _testCancellation = cancellation;
        IsTesting = true;
        UpdateCanTest(connection, row);
        ShowTestResult(TestingText, warning: false);
        try
        {
            // On a worker: the test reads the stored key, and the keyring is
            // never waited for on the interface thread.
            AssistantTestResult result = await Task.Run(() => AssistantConnectionTest.RunAsync(trial, cancellation.Token));
            if (generation != _testGeneration)
            {
                return;
            }

            // Claude's list becomes the list of names. The model typed stays,
            // written as the list writes it when it is a listed name.
            if (claude)
            {
                List<string> models = result.Models ?? [];
                if (models.Count > 0)
                {
                    ShowClaudeModels(models);
                }

                string model = result.Model ?? string.Empty;
                if (model.Length > 0 && !string.Equals(ClaudeModel, model, StringComparison.Ordinal))
                {
                    _filling = true;
                    try
                    {
                        ClaudeModel = model;
                    }
                    finally
                    {
                        _filling = false;
                    }

                    Edited?.Invoke(this, EventArgs.Empty);
                }

                // The result is for the setup as it now reads.
                AssistantConnection? now = FormConnection();
                _testedSetup = TestSetup(now, KeyRowFor(now));
            }

            ShowTestResult(SettingsWords.Here(result.Message), warning: !result.Succeeded);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (generation == _testGeneration)
            {
                ShowTestResult(AssistantTestWords.DescribeTest(ex, connection), warning: false);
            }
        }
        finally
        {
            cancellation.Dispose();
            _testCancellation = null;
            IsTesting = false;
            RefreshTestState();
        }
    }

    private bool CanTestConnection() => _canTest;

    // The page is left: a test still running is stopped, as closing today's
    // window stopped it.
    internal void StopTest() => _testCancellation?.Cancel();

    private void ShowClaudeModels(IEnumerable<string> models)
    {
        ClaudeModels.Clear();
        foreach (string name in models)
        {
            ClaudeModels.Add(name);
        }

        OnPropertyChanged(nameof(ListedClaudeModel));
    }

    private void ShowTestResult(string message, bool warning)
    {
        TestResultIsWarning = warning && message.Length > 0;
        TestResult = message;
    }

    // The model typed, or today's first when the box is empty (:1574-1579).
    private string ClaudeModelText()
    {
        string model = ClaudeModel.Trim();
        return model.Length == 0 ? s_claudeModels[0] : model;
    }

    private static bool IsUsableClaudeModel(string model) => UsableClaudeModel().IsMatch(model);

    [GeneratedRegex("^[A-Za-z0-9._:@-]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex UsableClaudeModel();

    // ApplyAssistantTo (:1973-1984).
    private void ApplyAssistantTo(AssistantSettings assistant)
    {
        assistant.Enabled = AssistantEnabled;
        assistant.Provider = IsCompatible ? AssistantProvider.Compatible : AssistantProvider.Claude;
        assistant.ClaudeModel = ClaudeModelText();
        assistant.Endpoint = Endpoint.Trim().TrimEnd('/');
        assistant.EndpointModel = EndpointModel.Trim();
    }

    // The service the page's setup names, or none while the assistant is
    // off or a server has no usable address or model (FormConnection).
    private AssistantConnection? FormConnection()
    {
        if (!AssistantEnabled)
        {
            return null;
        }

        var assistant = new AssistantSettings();
        ApplyAssistantTo(assistant);
        return OnlineAccess.ConnectionFor(assistant);
    }

    private KeyRowViewModel KeyRowFor(AssistantConnection? connection) =>
        connection is { Provider: AssistantProvider.Compatible } ? ServerKey : ClaudeKey;

    // What a test result is for: the service, model, address, and key.
    private string TestSetup(AssistantConnection? connection, KeyRowViewModel row)
    {
        if (connection is null)
        {
            return string.Empty;
        }

        Uri? endpoint = connection.Endpoint;
        return string.Join(
            "|",
            connection.ServiceId,
            connection.Model,
            OnlineAccess.OriginOf(endpoint),
            endpoint?.AbsolutePath,
            row.WillHaveKey.ToString(),
            Keys.Sum(key => key.Edits).ToString(CultureInfo.InvariantCulture));
    }

    private void OnServiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OnlineServiceRow.IsOn))
        {
            Changed();
        }
    }

    partial void OnWorkOfflineChanged(bool value) => Changed();

    partial void OnAssistantEnabledChanged(bool value) => Changed();

    partial void OnProviderChanged(AssistantProvider value) => Changed();

    partial void OnClaudeModelChanged(string value) => Changed();

    partial void OnEndpointChanged(string value) => Changed();

    partial void OnEndpointModelChanged(string value) => Changed();

    // The person changed something Save writes.
    private void Changed()
    {
        if (_filling)
        {
            return;
        }

        Refresh();
        Edited?.Invoke(this, EventArgs.Empty);
    }

    // Everything one choice decides for another (RefreshOnlineState,
    // RefreshAssistantState, RefreshKeyState, RefreshChoices, RefreshTestState).
    private void Refresh()
    {
        Uri? endpoint = OnlineAccess.ParseAssistantEndpoint(Endpoint);
        foreach (OnlineServiceRow row in Services)
        {
            row.CanSwitch = !WorkOffline;
            if (row.IsAssistant)
            {
                row.IsChosen = AssistantEnabled &&
                    (row.Id == OnlineServiceCatalog.AssistantCompatible ? IsCompatible : IsClaude);
            }
        }

        // A server key goes only to the address it was added for. A stored
        // key can always be removed; adding one needs its service.
        bool outdated = ServerKey.HasKey &&
            !string.Equals(_endpointKeyOrigin, OnlineAccess.OriginOf(endpoint), StringComparison.OrdinalIgnoreCase);
        OpenAlexKey.ShowRules(outdated: false, mayAdd: true, mayChange: _mayChangeKeys);
        ClaudeKey.ShowRules(outdated: false, mayAdd: ClaudeActive, mayChange: _mayChangeKeys);
        ServerKey.ShowRules(outdated, mayAdd: ServerActive && endpoint is not null, mayChange: _mayChangeKeys);

        (string message, bool usable) = EndpointCheck(Endpoint);
        EndpointCheckText = message;
        EndpointCheckIsProblem = !usable && Endpoint.Trim().Length > 0 && ServerActive;

        ChoicesText = _forgetChoices ? WillForgetText
            : _confirmedUses == 0 ? AsksEveryTimeText
            : "Don't Ask Again choices saved: " + _confirmedUses.ToString(CultureInfo.CurrentCulture) + ". Each is for one feature with one service.";
        ForgetChoicesCommand.NotifyCanExecuteChanged();

        OnPropertyChanged(nameof(ChoiceEnabled));
        OnPropertyChanged(nameof(ClaudeActive));
        OnPropertyChanged(nameof(ServerActive));
        OnPropertyChanged(nameof(AutomaticChecksAllowed));
        RefreshTestState();
    }

    // Test Connection is available for a complete setup while online, and
    // says what it will send; a result stays only for the setup it tested
    // (RefreshTestState, :1375-1398).
    private void RefreshTestState()
    {
        AssistantConnection? connection = FormConnection();
        KeyRowViewModel row = KeyRowFor(connection);
        string setup = TestSetup(connection, row);
        if (!string.Equals(setup, _testedSetup, StringComparison.Ordinal))
        {
            // A test of the setup as it was is stopped; its answer would no
            // longer apply.
            _testCancellation?.Cancel();
            _testedSetup = setup;
            _testGeneration++;
            ShowTestResult(string.Empty, warning: false);
        }

        UpdateCanTest(connection, row);
    }

    private void UpdateCanTest(AssistantConnection? connection, KeyRowViewModel row)
    {
        // Claude can't be tested without a key; say so rather than offer it.
        bool needsKey = connection is { Provider: AssistantProvider.Claude } && !row.WillHaveKey;
        _canTest = _testCancellation is null && !WorkOffline && connection is not null && !needsKey;
        TestConnectionCommand.NotifyCanExecuteChanged();
        WhatTestSends = needsKey ? NeedsClaudeKeyText : SettingsWords.Here(AssistantConnectionTest.WhatIsSent(connection, row.WillHaveKey));
    }

    // One key a save adds (Key) or removes (Key null), and the row's count of
    // changes when the save took it. It is never written or shown.
    internal sealed record KeyChange(KeyRowViewModel Row, string? Key, int Edits)
    {
        public override string ToString() => Row.Name;
    }

    // The online values as the settings held them before a save, so a save
    // that fails can put them back.
    internal sealed record Kept(
        bool WorkOffline,
        List<string> TurnedOff,
        bool Enabled,
        AssistantProvider Provider,
        string ClaudeModel,
        string Endpoint,
        string EndpointModel,
        string EndpointKeyOrigin,
        List<string> ConfirmedUses)
    {
        public static Kept From(AppSettings settings)
        {
            OnlineServicesSettings online = settings.OnlineServices ??= new OnlineServicesSettings();
            AssistantSettings assistant = online.Assistant ??= new AssistantSettings();
            return new Kept(
                online.WorkOffline,
                [.. online.TurnedOff ?? []],
                assistant.Enabled,
                assistant.Provider,
                assistant.ClaudeModel,
                assistant.Endpoint,
                assistant.EndpointModel,
                assistant.EndpointKeyOrigin,
                [.. assistant.ConfirmedUses ?? []]);
        }

        public void Restore(AppSettings settings)
        {
            OnlineServicesSettings online = settings.OnlineServices ??= new OnlineServicesSettings();
            AssistantSettings assistant = online.Assistant ??= new AssistantSettings();
            online.WorkOffline = WorkOffline;
            online.TurnedOff = [.. TurnedOff];
            assistant.Enabled = Enabled;
            assistant.Provider = Provider;
            assistant.ClaudeModel = ClaudeModel;
            assistant.Endpoint = Endpoint;
            assistant.EndpointModel = EndpointModel;
            assistant.EndpointKeyOrigin = EndpointKeyOrigin;
            assistant.ConfirmedUses = [.. ConfirmedUses];
        }
    }
}
