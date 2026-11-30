// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "TurboCopy",
    platforms: [
        .macOS(.v14)
    ],
    products: [
        .library(name: "TurboCopyCore", targets: ["TurboCopyCore"]),
        .executable(name: "TurboCopy", targets: ["TurboCopyApp"])
    ],
    targets: [
        .target(
            name: "TurboCopyCore",
            path: "Sources/TurboCopyCore"
        ),
        .executableTarget(
            name: "TurboCopyApp",
            dependencies: ["TurboCopyCore"],
            path: "Sources/TurboCopyApp"
        ),
        .testTarget(
            name: "TurboCopyTests",
            dependencies: ["TurboCopyCore"],
            path: "Tests/TurboCopyTests"
        )
    ]
)
