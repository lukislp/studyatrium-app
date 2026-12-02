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
    ],
    targets: [
        .target(name: "StudySnapshot"),
        .testTarget(name: "StudySnapshotTests", dependencies: ["StudySnapshot"]),
    ]
)
