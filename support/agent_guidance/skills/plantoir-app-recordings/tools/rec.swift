// rec: records the app window's rectangle to a .mov with ScreenCaptureKit,
// with the pointer showing, then stops by itself. Needs macOS 15 or later.
// Usage: rec out.mov seconds x y width height
// (x and y are measured from the top left of the main display, as System
// Events reports a window's position)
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

func displayHolding(_ rectangle: CGRect, among displays: [SCDisplay]) -> SCDisplay? {
    let middle: CGPoint = CGPoint(x: rectangle.midX, y: rectangle.midY)
    for display in displays {
        if CGDisplayBounds(display.displayID).contains(middle) {
            return display
        }
    }
    return nil
}

func record(_ rectangle: CGRect, for seconds: Double, to file: URL) async throws -> String? {
    let content: SCShareableContent = try await SCShareableContent.current
    guard let display = displayHolding(rectangle, among: content.displays) else {
        return "No monitor holds the middle of that rectangle."
    }
    let displayBounds: CGRect = CGDisplayBounds(display.displayID)
    let filter: SCContentFilter = SCContentFilter(display: display, excludingWindows: [])
    let scale: CGFloat = CGFloat(filter.pointPixelScale)

    let configuration: SCStreamConfiguration = SCStreamConfiguration()
    configuration.sourceRect = CGRect(
        x: rectangle.minX - displayBounds.minX, y: rectangle.minY - displayBounds.minY,
        width: rectangle.width, height: rectangle.height)
    configuration.width = Int(rectangle.width * scale)
    configuration.height = Int(rectangle.height * scale)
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

guard CommandLine.arguments.count == 7,
      let seconds = Double(CommandLine.arguments[2]),
      let x = Double(CommandLine.arguments[3]),
      let y = Double(CommandLine.arguments[4]),
      let width = Double(CommandLine.arguments[5]),
      let height = Double(CommandLine.arguments[6]) else {
    print("Usage: rec out.mov seconds x y width height")
    exit(1)
}

do {
    let file: URL = URL(fileURLWithPath: CommandLine.arguments[1])
    let rectangle: CGRect = CGRect(x: x, y: y, width: width, height: height)
    if let problem = try await record(rectangle, for: seconds, to: file) {
        print(problem)
        exit(1)
    }
    print("done")
} catch {
    print("The recording could not be made: \(error.localizedDescription)")
    exit(1)
}
