// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "Wintry",
    platforms: [.macOS(.v14)],
    dependencies: [
        .package(url: "https://github.com/sindresorhus/KeyboardShortcuts", from: "2.2.0"),
        .package(url: "https://github.com/sparkle-project/Sparkle", from: "2.6.0"),
    ],
    targets: [
        .executableTarget(
            name: "Wintry",
            dependencies: [
                "KeyboardShortcuts",
                .product(name: "Sparkle", package: "Sparkle"),
            ],
            path: "Sources/Wintry"
        ),
        .testTarget(
            name: "WintryTests",
            dependencies: ["Wintry"],
            path: "Tests/WintryTests"
        ),
    ]
)
