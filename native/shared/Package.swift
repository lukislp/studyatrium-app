// swift-tools-version:5.9
import PackageDescription

// The study snapshot reader (Sources/StudySnapshot) shared by the home screen widgets and the App
// Intents extension. This package exists only so that `swift test` can run it on a Mac (CI job
// test-swift); the app is not built from it. The Xcode project (native/ios-signing/project.yml)
// compiles the very same file into StudyLifeWidgetsShell and StudyLifeIntentsShell.
let package = Package(
    name: "StudySnapshot",
    platforms: [.macOS(.v13), .iOS(.v16)],
    products: [
        .library(name: "StudySnapshot", targets: ["StudySnapshot"]),
        .library(name: "AccessiblePresentation", targets: ["AccessiblePresentation"]),
        .library(name: "OpenInAppIntents", targets: ["OpenInAppIntents"]),
    ],
    targets: [
        .target(name: "StudySnapshot"),
        .testTarget(name: "StudySnapshotTests", dependencies: ["StudySnapshot"]),
        // AccessiblePresentation.swift: the palette, glyph, icon button, scaled type and spoken duration helpers
        // of the Live Activity, the widgets and the watch, one file that lies beside this manifest, so the
        // target takes exactly that file. Its pure parts (the spoken duration, the palette's colour values) are
        // tested here; the views that call it are compiled by the Xcode project.
        .target(
            name: "AccessiblePresentation",
            path: ".",
            exclude: ["Sources", "Tests"],
            sources: ["AccessiblePresentation.swift"]
        ),
        .testTarget(name: "AccessiblePresentationTests", dependencies: ["AccessiblePresentation"]),
        // Sources/OpenInAppIntents: the intent the Siri extension hands over to so that the app opens on a page,
        // and the hub that keeps the page until .NET has registered. The app (native/ios-liveactivity/build.sh)
        // and the App Intents extension (project.yml) compile the very same file; the hand-over and its
        // cold-start buffering are tested here.
        .target(name: "OpenInAppIntents"),
        .testTarget(name: "OpenInAppIntentsTests", dependencies: ["OpenInAppIntents"]),
    ]
)
