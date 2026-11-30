import AppIntents

/// Entry point of the App Intents extension (app.studylife.mobile.intents). It has no code of its
/// own: the intents it can run are the ones compiled into this target (StudyStatsQueryIntents.swift),
/// which Xcode lists in the extension's Metadata.appintents. The App Shortcuts (Siri phrases) stay
/// in the app's StudyLifeAppShortcuts provider; iOS runs a background intent in this extension
/// when the type is in both bundles, so the app process is not launched for the read-only queries.
@main
struct StudyLifeIntentsExtension: AppIntentsExtension {}
