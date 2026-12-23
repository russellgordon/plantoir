// frames: prints a video's length and size, and writes six of its frames
// side by side to one picture, the last one half a second from the end.
// Usage: frames take.mov frames.png
import AppKit
import AVFoundation

guard CommandLine.arguments.count == 3 else {
    print("Usage: frames take.mov frames.png")
    exit(1)
}
let videoFile: URL = URL(fileURLWithPath: CommandLine.arguments[1])
let pictureFile: URL = URL(fileURLWithPath: CommandLine.arguments[2])

do {
    let asset: AVURLAsset = AVURLAsset(url: videoFile)
    let seconds: Double = try await asset.load(.duration).seconds
    guard let track = try await asset.loadTracks(withMediaType: .video).first else {
        print("There is no video in \(videoFile.lastPathComponent).")
        exit(1)
    }
    let size: CGSize = try await track.load(.naturalSize)
    print("length \(seconds) seconds, size \(Int(size.width)) by \(Int(size.height))")

    let generator: AVAssetImageGenerator = AVAssetImageGenerator(asset: asset)
    generator.appliesPreferredTrackTransform = true
    // The very frame asked for, not a nearby one: the last frame is the point.
    generator.requestedTimeToleranceBefore = .zero
    generator.requestedTimeToleranceAfter = .zero

    let times: [Double] = [
        min(1, seconds / 10), seconds * 0.25, seconds * 0.45, seconds * 0.65, seconds * 0.85,
        max(0, seconds - 0.5),
    ]
    var frames: [CGImage] = []
    for time in times {
        let moment: CMTime = CMTime(seconds: time, preferredTimescale: 600)
        frames.append(try await generator.image(at: moment).image)
    }

    // Each frame at half its size, in one row.
    let frameWidth: Int = frames[0].width / 2
    let frameHeight: Int = frames[0].height / 2
    guard let canvas = CGContext(
        data: nil, width: frameWidth * frames.count, height: frameHeight, bitsPerComponent: 8, bytesPerRow: 0,
        space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else {
        print("The picture could not be made.")
        exit(1)
    }
    var left: Int = 0
    for frame in frames {
        canvas.draw(frame, in: CGRect(x: left, y: 0, width: frameWidth, height: frameHeight))
        left += frameWidth
    }
    guard let row = canvas.makeImage(),
          let picture = NSBitmapImageRep(cgImage: row).representation(using: .png, properties: [:]) else {
        print("The picture could not be made.")
        exit(1)
    }
    try picture.write(to: pictureFile)
} catch {
    print("The frames could not be read: \(error.localizedDescription)")
    exit(1)
}
