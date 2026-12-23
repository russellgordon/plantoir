// rec: records ONE window, by its window number, to a .mov with
// ScreenCaptureKit, with the pointer showing, then stops by itself. Nothing
// else on the screen can come into the picture. Needs macOS 15 or later.
// Usage: rec windows processID             lists that app's windows
//        rec out.mov seconds windowNumber  records one of them
import AVFoundation
import CoreGraphics
import Foundation
import ScreenCaptureKit

/// Passes on how the recording ended: nil when the file was finished, or
/// what went wrong.
final class RecordingWatcher: NSObject, SCRecordingOutputDelegate, SCStreamDelegate {

    // MARK: - Stored properties

    let endings: AsyncStream<String?>.Continuation

    // MARK: - Initializer

    init(endings: AsyncStream<String?>.Continuation) {
        self.endings = endings
    }

    // MARK: - Functions

    func recordingOutputDidFinishRecording(_ recordingOutput: SCRecordingOutput) {
        endings.yield(nil)
    }

    func recordingOutput(_ recordingOutput: SCRecordingOutput, didFailWithError error: any Error) {
        endings.yield("The recording failed: \(error.localizedDescription)")
    }

    func stream(_ stream: SCStream, didStopWithError error: any Error) {
        endings.yield("The recording stopped early: \(error.localizedDescription)")
    }
}

func findWindow(numbered number: CGWindowID, among windows: [SCWindow]) -> SCWindow? {
    for window in windows {
        if window.windowID == number {
            return window
        }
    }
    return nil
}

/// Prints the number, position, size and title of each window on the screen
/// that belongs to one process.
func listWindows(ofProcess processID: pid_t) async throws {
    let content: SCShareableContent = try await SCShareableContent.excludingDesktopWindows(
        true, onScreenWindowsOnly: true)
    for window in content.windows {
        if window.owningApplication?.processID == processID {
            let frame: CGRect = window.frame
            print("window \(window.windowID): at \(Int(frame.minX)), \(Int(frame.minY)),",
                  "size \(Int(frame.width)) by \(Int(frame.height)), title \"\(window.title ?? "")\"")
        }
    }
}

func record(windowNumbered number: CGWindowID, for seconds: Double, to file: URL) async throws -> String? {
    let content: SCShareableContent = try await SCShareableContent.excludingDesktopWindows(
        true, onScreenWindowsOnly: true)
    guard let window = findWindow(numbered: number, among: content.windows) else {
        return "No window on the screen has the number \(number)."
    }
    // This one window, whatever is in front of it or behind it.
    let filter: SCContentFilter = SCContentFilter(desktopIndependentWindow: window)
    let scale: CGFloat = CGFloat(filter.pointPixelScale)

    let configuration: SCStreamConfiguration = SCStreamConfiguration()
    configuration.width = Int(filter.contentRect.width * scale)
    configuration.height = Int(filter.contentRect.height * scale)
    configuration.ignoreShadowsSingleWindow = true
    configuration.showsCursor = true
    configuration.minimumFrameInterval = CMTime(value: 1, timescale: 30)

    let (results, endings) = AsyncStream<String?>.makeStream()
    let watcher: RecordingWatcher = RecordingWatcher(endings: endings)

    let outputConfiguration: SCRecordingOutputConfiguration = SCRecordingOutputConfiguration()
    outputConfiguration.outputURL = file
    outputConfiguration.outputFileType = .mov
    outputConfiguration.videoCodecType = .h264
    let output: SCRecordingOutput = SCRecordingOutput(configuration: outputConfiguration, delegate: watcher)

    let stream: SCStream = SCStream(filter: filter, configuration: configuration, delegate: watcher)
    try stream.addRecordingOutput(output)
    try await stream.startCapture()
    try await Task.sleep(for: .seconds(seconds))
    try await stream.stopCapture()

    // The file is complete only once the recorder says so. Give up after 10
    // seconds rather than wait for ever.
    let limit: Task<Void, any Error> = Task {
        try await Task.sleep(for: .seconds(10))
        endings.yield("The file was not finished 10 seconds after the recording stopped.")
    }
    var problem: String? = nil
    for await ending in results {
        problem = ending
        break
    }
    limit.cancel()
    withExtendedLifetime(watcher) {}
    return problem
}

let usage: String = "Usage: rec windows processID\n       rec out.mov seconds windowNumber"
let arguments: [String] = CommandLine.arguments

// A program with no app of its own is not joined to the window server until
// it asks it something, and a window's recording fails without that.
_ = CGMainDisplayID()

do {
    if arguments.count == 3, arguments[1] == "windows", let processID = pid_t(arguments[2]) {
        try await listWindows(ofProcess: processID)
    } else if arguments.count == 4, let seconds = Double(arguments[2]), let number = CGWindowID(arguments[3]) {
        let file: URL = URL(fileURLWithPath: arguments[1])
        if let problem = try await record(windowNumbered: number, for: seconds, to: file) {
            print(problem)
            exit(1)
        }
        print("done")
    } else {
        print(usage)
        exit(1)
    }
} catch {
    print("The recording could not be made: \(error.localizedDescription)")
    exit(1)
}
