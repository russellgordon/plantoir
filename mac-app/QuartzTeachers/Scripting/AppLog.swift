import Foundation
import OSLog

/// Runtime logging, viewable in Console.app by filtering on the
/// subsystem below (or from a terminal with:
/// `log stream --predicate 'subsystem == "ca.russellgordon.Plantoir"'`).
enum AppLog {

    // MARK: - Stored properties

    nonisolated static let subsystem: String = "ca.russellgordon.Plantoir"

    /// Script output arriving, coalescing, and milestone progress.
    static let output: Logger = Logger(subsystem: subsystem, category: "output")

    /// Interface responsiveness — notably any stall between refreshes.
    static let interface: Logger = Logger(subsystem: subsystem, category: "interface")

    /// Restores: a program's own words when it fails (785b-5b0), which can
    /// name a backup's file, so they are logged private and shown nowhere.
    nonisolated static let restore: Logger = Logger(subsystem: subsystem, category: "restore")
}
