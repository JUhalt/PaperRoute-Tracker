using System.Runtime.InteropServices;

namespace PaperRoute.Desktop.Platform;

// libsecret by P/Invoke, the way Git Credential Manager reaches the Secret
// Service (start-up design 2.7, pull request K2). The library is the
// system's own, loaded at run time and never shipped (LGPL-2.1-or-later).
// Only libsecret's non-variadic calls are made (the critique's S7): the
// "..." forms (secret_password_lookup_sync, secret_password_store_sync)
// cannot be called safely from C#, so the attributes go in a GHashTable made
// through GLib (g_hash_table_new with g_str_hash and g_str_equal), and the
// "v" forms take it. The signatures are those of libsecret's reference
// (secret_password_lookupv_sync, secret_password_storev_sync,
// secret_password_clearv_sync, secret_password_free, secret_service_get_sync,
// secret_service_search_sync, secret_item_get_locked) and of GLib's; the
// keys-linux job in CI runs them against a real keyring.
//
// Every buffer that held a secret's text is zeroed before it is freed, and
// libsecret's own copy is freed by secret_password_free, which clears it.
// No call has a time limit: a locked keyring may show its own unlock prompt
// while a person types (start-up design 2.7, S6); the keyring protector
// limits only its availability probe, and calls everything on a worker.
public sealed class LibsecretCalls : ISecretServiceCalls
{
    public const string LibsecretName = "libsecret-1.so.0";
    public const string GlibName = "libglib-2.0.so.0";
    public const string GobjectName = "libgobject-2.0.so.0";

    // The schema of PaperRoute's item: libsecret matches it as the item's
    // xdg:schema attribute, so no other program's item is ever read.
    public const string SchemaName = "PaperRoute.Tracker.MasterKey";
    public const string ServiceAttribute = "service";
    public const string AccountAttribute = "account";

    // SecretServiceFlags: SECRET_SERVICE_OPEN_SESSION, SECRET_SERVICE_LOAD_COLLECTIONS.
    private const int OpenSessionAndLoadCollections = (1 << 1) | (1 << 2);

    // SecretSearchFlags: SECRET_SEARCH_ALL, and not SECRET_SEARCH_UNLOCK, so
    // a locked item is listed and stays locked, and no prompt is shown.
    private const int SearchAllWithoutUnlocking = 1 << 1;

    // A call that failed without saying why.
    private static readonly GlibError s_unexplained = new("none", 0);

    private readonly string _libsecretName;
    private readonly object _gate = new();
    private LibsecretState? _state;
    private Api? _api;

    public LibsecretCalls()
        : this(LibsecretName)
    {
    }

    // Another library name, for tests: a name that cannot exist shows the
    // missing-library path on every system.
    public LibsecretCalls(string libsecretName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(libsecretName);
        _libsecretName = libsecretName;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr ServiceGetSync(int flags, IntPtr cancellable, ref IntPtr error);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr ServiceSearchSync(IntPtr service, IntPtr schema, IntPtr attributes, int flags, IntPtr cancellable, ref IntPtr error);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ItemGetLocked(IntPtr item);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr PasswordLookupvSync(IntPtr schema, IntPtr attributes, IntPtr cancellable, ref IntPtr error);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PasswordStorevSync(IntPtr schema, IntPtr attributes, IntPtr collection, IntPtr label, IntPtr password, IntPtr cancellable, ref IntPtr error);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int PasswordClearvSync(IntPtr schema, IntPtr attributes, IntPtr cancellable, ref IntPtr error);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void FreePointer(IntPtr pointer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr HashTableNew(IntPtr hash, IntPtr equal);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int HashTableInsert(IntPtr table, IntPtr key, IntPtr value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr QuarkToString(uint quark);

    public LibsecretState Load()
    {
        lock (_gate)
        {
            if (_state is null)
            {
                _state = TryLoad(_libsecretName, out _api);
            }

            return _state.Value;
        }
    }

    public GlibError? Connect()
    {
        Api api = Loaded();
        IntPtr error = IntPtr.Zero;
        IntPtr service = api.ServiceGet(OpenSessionAndLoadCollections, IntPtr.Zero, ref error);
        if (service != IntPtr.Zero)
        {
            api.ObjectUnref(service);
        }

        return api.TakeError(error) ?? (service == IntPtr.Zero ? s_unexplained : null);
    }

    public GlibError? Lookup(string service, string account, out byte[]? secret)
    {
        secret = null;
        Api api = Loaded();
        using var query = new Query(api, service, account);
        IntPtr error = IntPtr.Zero;
        IntPtr found = api.Lookup(query.Schema, query.Attributes, IntPtr.Zero, ref error);
        if (found != IntPtr.Zero)
        {
            try
            {
                secret = CopyText(found);
            }
            finally
            {
                api.PasswordFree(found);
            }
        }

        return api.TakeError(error);
    }

    public GlibError? AnyLocked(string service, string account, out bool locked)
    {
        locked = false;
        Api api = Loaded();
        IntPtr error = IntPtr.Zero;
        IntPtr secretService = api.ServiceGet(0, IntPtr.Zero, ref error);
        if (secretService == IntPtr.Zero)
        {
            return api.TakeError(error) ?? s_unexplained;
        }

        try
        {
            using var query = new Query(api, service, account);
            IntPtr list = api.Search(secretService, query.Schema, query.Attributes, SearchAllWithoutUnlocking, IntPtr.Zero, ref error);
            try
            {
                // A GList: data, then next.
                for (IntPtr node = list; node != IntPtr.Zero; node = Marshal.ReadIntPtr(node, IntPtr.Size))
                {
                    IntPtr item = Marshal.ReadIntPtr(node);
                    if (item != IntPtr.Zero)
                    {
                        locked |= api.ItemLocked(item) != 0;
                        api.ObjectUnref(item);
                    }
                }
            }
            finally
            {
                if (list != IntPtr.Zero)
                {
                    api.ListFree(list);
                }
            }

            return api.TakeError(error);
        }
        finally
        {
            api.ObjectUnref(secretService);
        }
    }

    public GlibError? Store(string service, string account, string label, byte[] secret, out bool stored)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(secret);
        stored = false;
        Api api = Loaded();
        using var query = new Query(api, service, account);
        IntPtr labelText = Marshal.StringToCoTaskMemUTF8(label);
        int size = secret.Length + 1;
        IntPtr password = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.Copy(secret, 0, password, secret.Length);
            Marshal.WriteByte(password, secret.Length, 0);
            IntPtr error = IntPtr.Zero;

            // A null collection is the default one (the login keyring on GNOME).
            stored = api.Store(query.Schema, query.Attributes, IntPtr.Zero, labelText, password, IntPtr.Zero, ref error) != 0;
            return api.TakeError(error);
        }
        finally
        {
            Marshal.Copy(new byte[size], 0, password, size);
            Marshal.FreeHGlobal(password);
            Marshal.FreeCoTaskMem(labelText);
        }
    }

    public GlibError? Clear(string service, string account, out bool removed)
    {
        Api api = Loaded();
        using var query = new Query(api, service, account);
        IntPtr error = IntPtr.Zero;
        removed = api.Clear(query.Schema, query.Attributes, IntPtr.Zero, ref error) != 0;
        return api.TakeError(error);
    }

    private Api Loaded()
    {
        lock (_gate)
        {
            return _api ?? throw new InvalidOperationException("libsecret is not loaded.");
        }
    }

    private static LibsecretState TryLoad(string libsecretName, out Api? api)
    {
        api = null;
        if (!NativeLibrary.TryLoad(libsecretName, out IntPtr secret) ||
            !NativeLibrary.TryLoad(GlibName, out IntPtr glib) ||
            !NativeLibrary.TryLoad(GobjectName, out IntPtr gobject))
        {
            return LibsecretState.Missing;
        }

        api = Api.TryCreate(secret, glib, gobject);
        return api is null ? LibsecretState.TooOld : LibsecretState.Loaded;
    }

    // The bytes of a C string, without its terminating zero.
    private static byte[] CopyText(IntPtr text)
    {
        int length = 0;
        while (Marshal.ReadByte(text, length) != 0)
        {
            length++;
        }

        byte[] copy = new byte[length];
        Marshal.Copy(text, copy, 0, length);
        return copy;
    }

    // libsecret's SecretSchema in unmanaged memory, laid out as its header
    // declares it: the name, the flags, 32 attributes of a name and a type
    // each (a null name ends the list), then reserved fields. Every field is
    // pointer-aligned on the 64-bit systems PaperRoute runs on, so the block
    // is 74 pointers, all zero but the ones written here.
    public sealed class SchemaBlock : IDisposable
    {
        public const int AttributeSlots = 32;

        // SecretSchemaFlags: SECRET_SCHEMA_NONE, so the schema's name must match.
        public const int Flags = 0;

        // SecretSchemaAttributeType: SECRET_SCHEMA_ATTRIBUTE_STRING.
        public const int StringAttribute = 0;

        private readonly List<IntPtr> _strings = [];

        public SchemaBlock(string name, IReadOnlyList<string> attributeNames)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            ArgumentNullException.ThrowIfNull(attributeNames);
            if (attributeNames.Count >= AttributeSlots)
            {
                throw new ArgumentOutOfRangeException(nameof(attributeNames), "A libsecret schema holds at most 31 attributes and an end mark.");
            }

            Pointer = Marshal.AllocHGlobal(Size);
            Marshal.Copy(new byte[Size], 0, Pointer, Size);
            Marshal.WriteIntPtr(Pointer, NameOffset, Text(name));
            Marshal.WriteInt32(Pointer, FlagsOffset, Flags);
            for (int i = 0; i < attributeNames.Count; i++)
            {
                Marshal.WriteIntPtr(Pointer, AttributeNameOffset(i), Text(attributeNames[i]));
                Marshal.WriteInt32(Pointer, AttributeTypeOffset(i), StringAttribute);
            }
        }

        public static int Size => 74 * IntPtr.Size;

        public static int NameOffset => 0;

        public static int FlagsOffset => IntPtr.Size;

        public IntPtr Pointer { get; private set; }

        public static int AttributeNameOffset(int index) => (2 + (2 * index)) * IntPtr.Size;

        public static int AttributeTypeOffset(int index) => AttributeNameOffset(index) + IntPtr.Size;

        public void Dispose()
        {
            if (Pointer == IntPtr.Zero)
            {
                return;
            }

            Marshal.FreeHGlobal(Pointer);
            Pointer = IntPtr.Zero;
            foreach (IntPtr text in _strings)
            {
                Marshal.FreeCoTaskMem(text);
            }

            _strings.Clear();
        }

        private IntPtr Text(string value)
        {
            IntPtr text = Marshal.StringToCoTaskMemUTF8(value);
            _strings.Add(text);
            return text;
        }
    }

    // One call's schema and attributes; the table owns none of its strings
    // (no destroy functions), so they are freed here after the table.
    private sealed class Query : IDisposable
    {
        private readonly Api _api;
        private readonly SchemaBlock _schema;
        private readonly IntPtr[] _texts;

        public Query(Api api, string service, string account)
        {
            ArgumentException.ThrowIfNullOrEmpty(service);
            ArgumentException.ThrowIfNullOrEmpty(account);
            _api = api;
            _schema = new SchemaBlock(SchemaName, [ServiceAttribute, AccountAttribute]);
            _texts =
            [
                Marshal.StringToCoTaskMemUTF8(ServiceAttribute),
                Marshal.StringToCoTaskMemUTF8(service),
                Marshal.StringToCoTaskMemUTF8(AccountAttribute),
                Marshal.StringToCoTaskMemUTF8(account),
            ];
            Attributes = api.NewTable();
            api.Insert(Attributes, _texts[0], _texts[1]);
            api.Insert(Attributes, _texts[2], _texts[3]);
        }

        public IntPtr Schema => _schema.Pointer;

        public IntPtr Attributes { get; }

        public void Dispose()
        {
            _api.TableUnref(Attributes);
            foreach (IntPtr text in _texts)
            {
                Marshal.FreeCoTaskMem(text);
            }

            _schema.Dispose();
        }
    }

    private sealed class Api
    {
        private readonly HashTableNew _tableNew;
        private readonly HashTableInsert _insert;
        private readonly QuarkToString _quarkToString;
        private readonly FreePointer _errorFree;
        private readonly IntPtr _strHash;
        private readonly IntPtr _strEqual;

        private Api(IntPtr secret, IntPtr glib, IntPtr gobject)
        {
            ServiceGet = Export<ServiceGetSync>(secret, "secret_service_get_sync");
            Search = Export<ServiceSearchSync>(secret, "secret_service_search_sync");
            ItemLocked = Export<ItemGetLocked>(secret, "secret_item_get_locked");
            Lookup = Export<PasswordLookupvSync>(secret, "secret_password_lookupv_sync");
            Store = Export<PasswordStorevSync>(secret, "secret_password_storev_sync");
            Clear = Export<PasswordClearvSync>(secret, "secret_password_clearv_sync");
            PasswordFree = Export<FreePointer>(secret, "secret_password_free");
            _tableNew = Export<HashTableNew>(glib, "g_hash_table_new");
            _insert = Export<HashTableInsert>(glib, "g_hash_table_insert");
            TableUnref = Export<FreePointer>(glib, "g_hash_table_unref");
            _quarkToString = Export<QuarkToString>(glib, "g_quark_to_string");
            _errorFree = Export<FreePointer>(glib, "g_error_free");
            ListFree = Export<FreePointer>(glib, "g_list_free");
            _strHash = NativeLibrary.GetExport(glib, "g_str_hash");
            _strEqual = NativeLibrary.GetExport(glib, "g_str_equal");
            ObjectUnref = Export<FreePointer>(gobject, "g_object_unref");
        }

        public ServiceGetSync ServiceGet { get; }

        public ServiceSearchSync Search { get; }

        public ItemGetLocked ItemLocked { get; }

        public PasswordLookupvSync Lookup { get; }

        public PasswordStorevSync Store { get; }

        public PasswordClearvSync Clear { get; }

        public FreePointer PasswordFree { get; }

        public FreePointer TableUnref { get; }

        public FreePointer ListFree { get; }

        public FreePointer ObjectUnref { get; }

        // Null when a call is missing: a libsecret older than these calls.
        public static Api? TryCreate(IntPtr secret, IntPtr glib, IntPtr gobject)
        {
            try
            {
                return new Api(secret, glib, gobject);
            }
            catch (EntryPointNotFoundException)
            {
                return null;
            }
        }

        public IntPtr NewTable() => _tableNew(_strHash, _strEqual);

        public void Insert(IntPtr table, IntPtr key, IntPtr value) => _insert(table, key, value);

        // The domain and code of a GError, which is then freed; its message is
        // not read.
        public GlibError? TakeError(IntPtr error)
        {
            if (error == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                // A GError: the domain (a GQuark, 32 bits), the code (a gint), the message.
                uint domain = unchecked((uint)Marshal.ReadInt32(error, 0));
                int code = Marshal.ReadInt32(error, 4);
                return new GlibError(Marshal.PtrToStringUTF8(_quarkToString(domain)) ?? "unknown", code);
            }
            finally
            {
                _errorFree(error);
            }
        }

        private static T Export<T>(IntPtr library, string name)
            where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));
    }
}
