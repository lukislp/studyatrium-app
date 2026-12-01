// swift-tools-version:5.9
import PackageDescription

// The part of the notification service extension that needs no device: decoding, decryption and
// the strict reader of relay.v1 alert content (Sources/RelayContent). This package exists only so
// that `swift test` can run that code on a Mac (CI job test-swift); the app is not built from it.
// The Xcode project (native/ios-signing/project.yml, target StudyLifePushShell) compiles the very
// same files into the extension, next to NotificationService.swift and ContentKeyStore.swift,
// which use UserNotifications and the keychain and are therefore not part of this package.
let package = Package(
    name: "RelayContent",
    platforms: [.macOS(.v13), .iOS(.v16)],
    products: [
        .library(name: "RelayContent", targets: ["RelayContent"]),
    ],
    targets: [
        .target(name: "RelayContent"),
        .testTarget(name: "RelayContentTests", dependencies: ["RelayContent"]),
    ]
)
