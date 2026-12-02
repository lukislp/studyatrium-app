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
/// The phrases of the Siri languages besides German and English are <lang>.lproj/AppShortcuts.strings
/// next to this file, in the same bundle. "Open focus timer" needs OpenURLIntent (iOS 18); on older
/// systems the three queries are the shortcuts.
public struct StudyLifeAppShortcuts: AppShortcutsProvider {
    public static var appShortcuts: [AppShortcut] {
        if #available(iOS 18.0, *) {
            AppShortcut(intent: StudyLifeOpenFocusShortcutIntent(), phrases: [
                "Starte Fokus-Timer in \(.applicationName)",
                "Fokus in \(.applicationName) starten",
                "Öffne den Fokus-Timer in \(.applicationName)",
                "Starte Fokus in \(.applicationName)",
                "Starte die Lernzeit in \(.applicationName)",
                "Lernzeit in \(.applicationName) starten",
                "Starte einen Timer in \(.applicationName)",
                "Öffne Fokus in \(.applicationName)",
                "Öffne die Lernzeit in \(.applicationName)",
                "Start focus timer in \(.applicationName)",
                "Start focus in \(.applicationName)",
                "Begin focus in \(.applicationName)",
                "Launch focus timer in \(.applicationName)",
                "Open focus in \(.applicationName)",
                "Open focus timer in \(.applicationName)",
                "Start a focus session in \(.applicationName)",
                "Start studying in \(.applicationName)",
            ])
        }
        AppShortcut(intent: StudyLifeStreakQueryIntent(), phrases: [
            "Wie ist meine Lernserie in \(.applicationName)",
            "Wie lang ist meine Serie in \(.applicationName)",
            "Wie lang ist meine Lernserie in \(.applicationName)",
            "Wie lange ist meine Serie in \(.applicationName)",
            "Wie lange ist meine Lernserie in \(.applicationName)",
            "Was ist meine Serie in \(.applicationName)",
            "Meine Lernserie in \(.applicationName)",
            "Zeig mir meine Lernserie in \(.applicationName)",
            "What's my streak in \(.applicationName)",
            "What is my streak in \(.applicationName)",
            "What's my study streak in \(.applicationName)",
            "How long is my streak in \(.applicationName)",
            "Check my streak in \(.applicationName)",
            "Show my streak in \(.applicationName)",
            "My streak in \(.applicationName)",
        ])
        AppShortcut(intent: StudyLifeTodayQueryIntent(), phrases: [
            "Wie viel habe ich heute in \(.applicationName) gelernt",
            "Meine heutige Lernzeit in \(.applicationName)",
            "Wie viel habe ich heute gelernt in \(.applicationName)",
            "Wie lange habe ich heute in \(.applicationName) gelernt",
            "Wie lange habe ich heute gelernt in \(.applicationName)",
            "Was ist meine Lernzeit heute in \(.applicationName)",
            "Lernzeit heute in \(.applicationName)",
            "Heutige Lernzeit in \(.applicationName)",
            "How much did I study today in \(.applicationName)",
            "How long did I study today in \(.applicationName)",
            "How much have I studied today in \(.applicationName)",
            "What's my study time today in \(.applicationName)",
            "Today's study time in \(.applicationName)",
            "Study time today in \(.applicationName)",
        ])
        AppShortcut(intent: StudyLifeWeekQueryIntent(), phrases: [
            "Wie viel habe ich diese Woche in \(.applicationName) gelernt",
            "Meine wöchentliche Lernzeit in \(.applicationName)",
            "Wie viel habe ich diese Woche gelernt in \(.applicationName)",
            "Wie lange habe ich diese Woche in \(.applicationName) gelernt",
            "Wie lange habe ich diese Woche gelernt in \(.applicationName)",
            "Was ist meine Lernzeit diese Woche in \(.applicationName)",
            "Lernzeit diese Woche in \(.applicationName)",
            "Wöchentliche Lernzeit in \(.applicationName)",
            "How much did I study this week in \(.applicationName)",
            "How long did I study this week in \(.applicationName)",
            "How much have I studied this week in \(.applicationName)",
            "What's my study time this week in \(.applicationName)",
            "This week's study time in \(.applicationName)",
            "Study time this week in \(.applicationName)",
            "My weekly study time in \(.applicationName)",
        ])
    }
}
