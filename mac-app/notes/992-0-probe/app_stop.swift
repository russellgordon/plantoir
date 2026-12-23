import Foundation

// Runs a launcher as ScriptRunner does (Foundation.Process on the app's own
// PseudoTerminal, compiled in from the product), and stops it on command:
//   send <text>   types a line        term   ScriptRunner.stopByUser()
//   ctrlc         ScriptRunner.cancelByUser(): ^C, then SIGTERM after 2 s
//   quit          this program ends, as Plantoir quitting does
@main
struct AppStop {
    static func main() throws {
        let terminal: PseudoTerminal = try PseudoTerminal()
        let process: Process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/bash")
        process.arguments = Array(CommandLine.arguments.dropFirst(2))
        process.standardInput = terminal.slaveHandle
        process.standardOutput = terminal.slaveHandle
        process.standardError = terminal.slaveHandle
        FileManager.default.createFile(atPath: CommandLine.arguments[1], contents: nil)
        let log: FileHandle = FileHandle(forWritingAtPath: CommandLine.arguments[1])!
        let reader: PseudoTerminalReader = PseudoTerminalReader(handle: terminal.masterHandle)
        reader.start(delivering: { text in
            try? log.write(contentsOf: Data(text.utf8))
        })
        process.terminationHandler = { finished in
            reader.readToTheEnd(delivering: { text in
                try? log.write(contentsOf: Data(text.utf8))
            })
            // What ScriptRunner.finishRun does with the terminal.
            terminal.masterHandle.readabilityHandler = nil
            try? terminal.masterHandle.close()
            try? terminal.slaveHandle.close()
            print("ENDED \(finished.terminationStatus)")
            fflush(stdout)
        }
        try process.run()
        print("STARTED \(process.processIdentifier)")
        fflush(stdout)
        while let line = readLine() {
            if line.hasPrefix("send ") {
                try terminal.masterHandle.write(contentsOf: Data((line.dropFirst(5) + "\n").utf8))
            } else if line == "term" {
                process.terminate()
            } else if line == "ctrlc" {
                try terminal.masterHandle.write(contentsOf: Data([3]))
                Thread.sleep(forTimeInterval: 2)
                if process.isRunning {
                    process.terminate()
                }
            } else if line == "quit" {
                exit(0)
            }
        }
    }
}

/// The one name PseudoTerminal.swift takes from ScriptRunner: a hook for tests.
nonisolated enum ScriptRunner {
    static func runTheReadHookForTests() {
    }
}
