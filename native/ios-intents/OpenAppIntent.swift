import AppIntents

/// Helper for "Open focus timer" before iOS 18 (OpenFocusShortcutIntent.swift): OpenURLIntent does not
/// exist there, so the shortcut hands this intent to the system as its `opensIntent`, and openAppWhenRun
/// brings StudyAtrium to the foreground on its start page.
///
/// It is not a shortcut of its own: not discoverable (no entry in the Shortcuts app or Spotlight) and not
/// listed in StudyLifeAppShortcuts, so Siri has no phrase for it. It does nothing else; the app is the
/// only thing it opens.
public struct StudyLifeOpenAppIntent: AppIntent {
    public static var title: LocalizedStringResource = "Open StudyAtrium"
    public static var isDiscoverable: Bool = false
    public static var openAppWhenRun: Bool = true

    public init() {}

    public func perform() async throws -> some IntentResult {
        .result()
    }
}
