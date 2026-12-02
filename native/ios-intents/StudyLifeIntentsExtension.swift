import AppIntents

/// Entry point of the App Intents extension (app.studylife.mobile.intents). It has no code of its
/// own: the extension is the one owner of the app's App Shortcuts. Its target compiles the
/// AppShortcutsProvider (StudyLifeAppShortcuts.swift), every intent the provider names
/// (StudyStatsQueryIntents.swift, OpenFocusShortcutIntent.swift), the phrases
/// (<lang>.lproj/AppShortcuts.strings) and the snapshot reader they share with the widgets
/// (native/shared/Sources/StudySnapshot/StudySnapshotStore.swift); Xcode lists all of it in the
/// extension's Metadata.appintents. When Siri runs a shortcut with the app closed, iOS launches this
/// extension (linkd "Launching process ... extension<app.studylife.mobile.intents>") and asks it for
/// the App Shortcuts, so none of these types may be in the app as well.
@main
struct StudyLifeIntentsExtension: AppIntentsExtension {}
