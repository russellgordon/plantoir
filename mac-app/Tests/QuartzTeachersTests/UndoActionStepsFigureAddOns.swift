import XCTest
@testable import QuartzTeachers

/// U4d-9 of #899: adding Obsidian figure add-ons, recorded from the real
/// code (`ObsidianFigureAddOns.install`, the pass `ObsidianFigureAddOnsQueue`
/// runs for every trigger) into `undo-action-steps.json`, after a preview's
/// found folders.
///
/// A course with `.obsidian`, its `plugins` folder and a list naming one
/// add-on of the teacher's, needing both figure add-ons: one step of each
/// add-on's folder (`createTree`) and the list (`writeFile`), made by the
/// sheet.
extension UndoActionStepsTests {

    // MARK: - Functions

    /// `addFigureAddOns`: two made folders and the list.
    @MainActor
    func recordTheFigureAddOnsActions() async throws -> [Recorded] {
        let root: URL = try UndoActionStepsTests.settingsRoot()
        let courseURL: URL = root.appendingPathComponent("courses/MPM2D", isDirectory: true)
        let settingsURL: URL = courseURL.appendingPathComponent(".obsidian", isDirectory: true)
        try FileManager.default.createDirectory(at: settingsURL.appendingPathComponent("plugins"), withIntermediateDirectories: true)
        try Data("{}".utf8).write(to: settingsURL.appendingPathComponent("app.json"))
        try Data("[\n  \"dataview\"\n]".utf8).write(to: settingsURL.appendingPathComponent(ObsidianFigureAddOns.listName))
        let carriedURL: URL = root.appendingPathComponent("carried", isDirectory: true)
        var addOns: [ObsidianFigureAddOn] = []
        for pinned in ObsidianFigureAddOns.pinned {
            let addOnURL: URL = carriedURL.appendingPathComponent(pinned.id)
            try FileManager.default.createDirectory(at: addOnURL, withIntermediateDirectories: true)
            var files: [ObsidianFigureAddOn.CarriedFile] = []
            for file in pinned.files {
                let text: String = file.name == "manifest.json"
                    ? "{\"id\":\"\(pinned.id)\",\"version\":\"\(pinned.version)\"}"
                    : "Plantoir's copy of \(pinned.id)/\(file.name)"
                let data: Data = Data(text.utf8)
                try data.write(to: addOnURL.appendingPathComponent(file.name))
                files.append(ObsidianFigureAddOn.CarriedFile(
                    name: file.name, bytes: data.count, sha256: ObsidianFigureAddOns.sha256(of: data)
                ))
            }
            addOns.append(ObsidianFigureAddOn(
                kind: pinned.kind, id: pinned.id, name: pinned.name, version: pinned.version, files: files
            ))
        }
        let recorded: Recorded = try await record("addFigureAddOns", root: root) {
            let results: [ObsidianFigureAddOns.Result] = ObsidianFigureAddOns.install(
                addOns, inCourseAt: courseURL, carriedFrom: carriedURL, defaultsFrom: nil
            )
            for result in results {
                XCTAssertEqual(result.outcome, .added, result.addOn.id)
            }
        }
        return [recorded]
    }
}
