// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "Wintry",
    platforms: [.macOS(.v14)],
    dependencies: [
        .package(url: "https://github.com/sindresorhus/KeyboardShortcuts", from: "2.2.0"),
    ],
    targets: [
        .executableTarget(
            name: "Wintry",
            dependencies: ["KeyboardShortcuts"],
            path: "Sources/Wintry"
        ),
        .testTarget(
            name: "WintryTests",
            dependencies: ["Wintry"],
            path: "Tests/WintryTests"
        ),
    ]
)
