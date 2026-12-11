namespace PaperRoute.ViewModels.Startup.OwnLibrary;

// The guards around a person's own library (start-up design question 4 and
// 2.6; build 6 W1a; the maintainer's answers of 2026-11-28 and 2026-12-04):
//   1. single instance, shared with PaperRoute 1.0.x on Windows: the own
//      library opens only with this copy's hold on its data root
//      (DiskLibrarySession.OpenOwn);
//   2. the schema pin: the person's library is opened only while the storage
//      version is PaperRoute 1.0.x's (TheOwnLibraryIsOpenedOnlyAtTheSchemaOf1_0),
//      so a test build can never lock 1.0.x out of the library;
//   3. a session that cannot save: no unreleased build saves a person's own
//      library before the maintainer lifts this guard on purpose, at the
//      Preview at the earliest (pull request PREVIEW1). This is the one
//      switch: every write of an own session (the library, a page, a delete,
//      the author file and the settings) asks it, through the session's
//      IsReadOnly.
public static class OwnLibraryGuard
{
    // The switch the Preview lifts (PREVIEW1), and nothing else.
    public static bool SavesThePersonsLibrary => false;

    // PaperRoute 1.0.x's storage version (StorageMigrationService.vb:13 on
    // master and on tag v1.0.1).
    public const int SchemaOf1_0 = 9;

    // What the schema pin's test says when the storage version moves.
    public const string SchemaPinMessage =
        "Opening a person's library would upgrade it past PaperRoute 1.0.x, which would then refuse it. Decide on #436 before changing this.";
}
