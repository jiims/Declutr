// swift-tools-version:5.10
import PackageDescription

// DeclutrCore has everything that isn't on screen, so that it can be tested by itself. Declutr is the app.
let package = Package(
    name: "Declutr",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "DeclutrCore"),
        .executableTarget(name: "Declutr", dependencies: ["DeclutrCore"]),
        // Makes the dummy files. Nothing is ever tested on real ones.
        .target(name: "Dummies", path: "Tests/Dummies"),
        .executableTarget(name: "make-dummies", dependencies: ["Dummies"], path: "Tests/MakeDummies"),
        .testTarget(name: "DeclutrCoreTests", dependencies: ["DeclutrCore", "Dummies"]),
    ]
)
