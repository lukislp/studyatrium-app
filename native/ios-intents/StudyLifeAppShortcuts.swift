import AppIntents

/// Registers the Siri phrases without manual setup in the Shortcuts app.
///
/// The one AppShortcutsProvider of the app. It lives in the App Intents extension
/// (StudyLifeIntentsShell, native/ios-signing/project.yml) together with every intent it names, and
/// nowhere else: when Siri runs an App Shortcut with the app closed, iOS launches the extension and
/// asks it for its App Shortcuts. Device log 2026-12-02 with the provider in the app only:
/// "linkd: Attempted to fetch Auto Shortcuts, but couldn't find the AppShortcutsProvider", then the
/// shortcut failed. Apple (WWDC23 "Explore enhancements to App Intents"): "Previously, you had to
/// define your App Shortcuts entirely in your main app bundle. This would mean that your app is
/// always launched in the background when an App Shortcut is run. Now you can define your App
/// Shortcuts in an App Intents extension." and (App Shortcuts documentation) "Define your shortcuts
/// in the same place you define the app intents that those shortcuts use."
///
/// The phrases written here are the English ones, the development language of the bundle. Every other
/// Siri language, German included, is <lang>.lproj/AppShortcuts.strings next to this file, in the same
/// bundle: its keys are exactly these phrases (`\(.applicationName)` is `${applicationName}` there), its
/// values the phrases to say. A key that is not written here exactly matches nothing, and iOS then
/// falls back to the English phrase whatever the Siri language is (scripts/apple/test_native_languages.py
/// checks it). The list is static on purpose, with no `if #available`: "Open focus timer" is registered
/// on every system and decides inside its intent what it can do (OpenFocusShortcutIntent.swift).
public struct StudyLifeAppShortcuts: AppShortcutsProvider {
    public static var appShortcuts: [AppShortcut] {
        AppShortcut(intent: StudyLifeOpenFocusShortcutIntent(), phrases: [
            "Start focus timer in \(.applicationName)",
            "Start focus in \(.applicationName)",
            "Begin focus in \(.applicationName)",
            "Launch focus timer in \(.applicationName)",
            "Open focus in \(.applicationName)",
            "Open focus timer in \(.applicationName)",
            "Start a focus session in \(.applicationName)",
            "Start studying in \(.applicationName)",
            "Open study time in \(.applicationName)",
        ])
        AppShortcut(intent: StudyLifeStreakQueryIntent(), phrases: [
            "What's my streak in \(.applicationName)",
            "What is my streak in \(.applicationName)",
            "What's my study streak in \(.applicationName)",
            "How long is my streak in \(.applicationName)",
            "Check my streak in \(.applicationName)",
            "Show my streak in \(.applicationName)",
            "My streak in \(.applicationName)",
            "How long is my study streak in \(.applicationName)",
        ])
        AppShortcut(intent: StudyLifeTodayQueryIntent(), phrases: [
            "How much did I study today in \(.applicationName)",
            "How long did I study today in \(.applicationName)",
            "How much have I studied today in \(.applicationName)",
            "What's my study time today in \(.applicationName)",
            "Today's study time in \(.applicationName)",
            "Study time today in \(.applicationName)",
            "My study time today in \(.applicationName)",
            "How long have I studied today in \(.applicationName)",
        ])
        AppShortcut(intent: StudyLifeWeekQueryIntent(), phrases: [
            "How much did I study this week in \(.applicationName)",
            "How long did I study this week in \(.applicationName)",
            "How much have I studied this week in \(.applicationName)",
            "What's my study time this week in \(.applicationName)",
            "This week's study time in \(.applicationName)",
            "Study time this week in \(.applicationName)",
            "My weekly study time in \(.applicationName)",
            "How long have I studied this week in \(.applicationName)",
        ])
    }
}
