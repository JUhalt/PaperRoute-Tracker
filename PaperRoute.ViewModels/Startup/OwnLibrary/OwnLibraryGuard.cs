namespace PaperRoute.ViewModels.Startup.OwnLibrary;

// The guards around a person's own library (start-up design question 4 and
// 2.6; build 6 W1a; the maintainer's answers of 2026-11-28 and 2026-12-04):
//   1. single instance, shared with PaperRoute 1.0.x on Windows: the own
//      library opens only with this copy's hold on its data root
//      (DiskLibrarySession.OpenOwn), so the two programs never write it at
//      the same time;
//   2. the schema pin: the person's library is opened only while the storage
//      version is PaperRoute 1.0.x's (TheOwnLibraryIsOpenedOnlyAtTheSchemaOf1_0),
//      so a Preview can never move a library past the schema 1.0.x reads and
//      lock 1.0.x out of it;
//   3. a session that cannot save, LIFTED for 1.1.0-preview.1 (the Preview
//      step, PREVIEW1; the maintainer's "Yes, publish Preview 1 when the
//      checks pass" of 2026-12-11): an own session now saves as any library
//      that may save does. Every write of an own session still asks this
//      switch through the session's IsReadOnly, and the session makes one
//      backup of the library before this build's first write to it
//      (DiskLibrarySession, FirstSaveBackup).
// Guards 1 and 2 stay exactly as they are: lifting the third makes them the
// ones that keep 1.0.x able to open what a Preview has saved.
public static class OwnLibraryGuard
{
    // The switch the Preview lifted (PREVIEW1), and nothing else.
    public static bool SavesThePersonsLibrary => true;

    // PaperRoute 1.0.x's storage version (StorageMigrationService.vb:13 on
    // master and on tag v1.0.1).
    public const int SchemaOf1_0 = 9;

    // What the schema pin's test says when the storage version moves.
    public const string SchemaPinMessage =
        "Opening a person's library would upgrade it past PaperRoute 1.0.x, which would then refuse it. Decide on #436 before changing this.";
}
