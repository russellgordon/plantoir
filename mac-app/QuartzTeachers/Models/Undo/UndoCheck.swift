import Foundation

/// Where one op stands in the working folder now, judged by content alone.
nonisolated enum UndoOpState: String, Equatable, Sendable {
    /// As the step left it.
    case after
    /// As it was before the step (already back, for an undo).
    case before
    /// Neither: changed since, missing, a folder, or not readable as text.
    case neither
    /// The teacher's file is there and could not be read just now (no
    /// permission, a disk error, a cloud file not downloaded yet): cannot
    /// tell now. Never "changed since": only content that was read and
    /// differs is (the director's ruling on U2b's review). Refused without
    /// clearing the list, to be tried again.
    case cannotTell
}

/// What the contract's `undo.checkCases` call a verdict.
nonisolated enum UndoCheckVerdict: String, Equatable, Sendable {
    case canUndo
    case alreadyBack
    case changedSince
    case canRedo
    case alreadyRedone
    /// A file it must read could not be read now (`UndoOpState.cannotTell`).
    case cannotTell
}

/// Which way a step is being moved.
nonisolated enum UndoDirection: Sendable {
    /// From before to after: making the step, or redoing it.
    case forward
    /// From after to before: undoing it.
    case backward
}

/// What is at a path, read once.
nonisolated enum UndoItem: Equatable, Sendable {
    case absent
    case file(Data)
    /// A folder or a link: something that is not a file.
    case notAFile
    /// Something is there and could not be read (EACCES, EIO, a file a
    /// cloud service has not downloaded): cannot tell now.
    case unreadable

    static func read(at url: URL) -> UndoItem {
        var information: stat = stat()
        let result: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return lstat(path, &information)
        }
        if result != 0 {
            if errno == ENOENT || errno == ENOTDIR {
                return .absent
            }
            return .unreadable
        }
        if (information.st_mode & S_IFMT) != S_IFREG {
            return .notAFile
        }
        guard let data = try? Data(contentsOf: url) else {
            return .unreadable
        }
        return .file(data)
    }

    var data: Data? {
        if case .file(let data) = self {
            return data
        }
        return nil
    }
}

/// The content check and the staged, all-or-nothing change (plan 3.2).
nonisolated enum UndoCheck {

    // MARK: - Functions

    /// Where an op stands in a file's current content. A move, a tree or an
    /// external op is judged on the disk as a whole (`wholeState`), never
    /// here.
    static func state(of op: UndoOp, in item: UndoItem) -> UndoOpState {
        if item == .unreadable && op.knownKind != .recompute {
            return .cannotTell
        }
        switch op.knownKind {
        case .writeFile:
            let currentSha: String?
            switch item {
            case .absent:
                currentSha = nil
            case .file(let data):
                currentSha = UndoHash.sha256(of: data)
            case .notAFile, .unreadable:
                return .neither
            }
            // Before wins when both match: then nothing need be written.
            if currentSha == op.beforeSha {
                return .before
            }
            if currentSha == op.afterSha {
                return .after
            }
            return .neither
        case .editLine:
            // A missing file is never "already back" for a line: the line's
            // page is gone, which is a change since (review 12).
            guard let data = item.data, let text = UndoText.decode(data), let key = op.key else {
                return .neither
            }
            let reading: UndoEntryReading = UndoLineOps.reading(key: key, in: text)
            if UndoLineOps.reading(reading, matches: op.before) {
                return .before
            }
            if UndoLineOps.reading(reading, matches: op.after) {
                return .after
            }
            return .neither
        case .replaceText:
            return UndoHunk.state(of: op, in: item)
        case .editJSON:
            return UndoJSONMember.state(of: op, in: item)
        case .recompute:
            return .after
        case .move, .moveApart, .setAside, .createTree, .removeTree, .external, .trash, .storeHeld, .replaceContents, .folderDeploy, .none:
            return .neither
        }
    }

    /// The contract's word for a state, for one direction.
    static func verdict(for state: UndoOpState, direction: UndoDirection) -> UndoCheckVerdict {
        switch (state, direction) {
        case (.after, .backward):
            return .canUndo
        case (.before, .backward):
            return .alreadyBack
        case (.before, .forward):
            return .canRedo
        case (.after, .forward):
            return .alreadyRedone
        case (.neither, _):
            return .changedSince
        case (.cannotTell, _):
            return .cannotTell
        }
    }

    /// The folder a step's paths are under, or nil when it cannot be
    /// reached. A step none of whose ops names a path (an `external` op
    /// alone) needs no folder: it is answered with the file system's root,
    /// which no op of it reads.
    static func root(of step: UndoStep, resolveRoot: (UndoWorkingFolder) -> URL?) -> URL? {
        var needsAFolder: Bool = false
        for op in step.ops where !op.pathsNamed.isEmpty {
            needsAFolder = true
        }
        if !needsAFolder {
            return URL(fileURLWithPath: "/", isDirectory: true)
        }
        guard let folder = step.workingFolder else {
            return nil
        }
        return resolveRoot(folder)
    }

    /// Every file an undo (`.backward`) or a redo (`.forward`) of these ops
    /// would write, checked first and writing nothing: refused, naming the
    /// first page in the way and how many others, when ANY op's content is
    /// neither as the step left it nor already where it is going, or is a
    /// line, a hunk or a member that cannot be placed. Only when no page is
    /// in the way is a blob missing from the list reported, as
    /// `contentMissing`.
    ///
    /// `keptOriginal`, given a page's path and the hash of the whole content
    /// a `writeFile` op wants there, answers that content from a kept
    /// original the step's own swap left beside the page (`-orig`) when its
    /// hash matches, for a blob the list no longer holds (Russell's ruling
    /// of 2026-11-20, 15:20, `undo.rule.recovery`): the page is put back
    /// from it instead of being refused `contentMissing`. Each such use is
    /// told to `keptOriginalUsed`, with what the page holds at that op (the
    /// content the other direction needs, which the swap is about to set
    /// aside), so the caller can write both back into the list before
    /// anything is swapped (the first review of U3c, MEDIUM).
    ///
    /// Ops on one file are applied to that file's text in turn (in reverse
    /// for an undo), so several lines on one page make one staged file. A
    /// move, a tree or an external op is judged on its own against what is
    /// there now (`wholeState`), and becomes one change of its own.
    ///
    /// `ownSeq` is the step's number for an Undo, a Redo or a recovery's
    /// put-back (nil while a step is made, when it has none yet): a move
    /// that carries edits is judged without the step's own staged files and
    /// kept originals inside its folder, on either side (the part-two
    /// review's M1, opKinds.wholeOps).
    ///
    /// `leavesApart` is true for an Undo or a Redo (never for making a step,
    /// nor for recovery): an op that stands apart (`UndoOp.standsApart`)
    /// and is found changed since, or an external op that cannot be set
    /// back now, is then LEFT where it is and named in `leftApart` instead
    /// of refusing the step, and the rest goes ahead (Russell's ruling of
    /// 2026-11-19 on Q3; #959; #897 piece B, seams 2 and 4).
    ///
    /// The one-page version that stood in for a first deploy's website
    /// (#1071 D4d): what the move knows, or what the step's own lines say.
    static func stoodIn(_ target: String, ofStep seq: Int?, journal: UndoJournal?, places: UndoExternalPlaces) -> UndoJSON? {
        if let known = places.stoodIn(target) {
            return known
        }
        guard let seq, let journal, let fold = try? journal.read() else {
            return nil
        }
        return fold.records[seq]?.stoodIn[target]
    }

    /// The step's `moveApart` ops (a section's website records) move as a
    /// GROUP (the director's decision of 2026-11-20, on #899): when any one
    /// of them is changed since (one host's deploy filled its place and
    /// another's did not), every one is left apart, so a section is never
    /// split across two websites (`groupStaysApart`).
    static func plan(
        _ ops: [UndoOp],
        direction: UndoDirection,
        root: URL,
        journal: UndoJournal,
        places: UndoExternalPlaces = UndoAppPlaces(),
        keptOriginal: ((_ path: String, _ sha: String) -> Data?)? = nil,
        keptOriginalUsed: ((UndoKeptOriginalUse) -> Void)? = nil,
        leavesApart: Bool = false,
        ownSeq: Int? = nil,
        takingIn: [String: URL] = [:]
    ) -> UndoPlan {
        var ordered: [UndoOp] = ops
        if direction == .backward {
            ordered = []
            var index: Int = ops.count - 1
            while index >= 0 {
                ordered.append(ops[index])
                index -= 1
            }
        }

        var pathsInOrder: [String] = []
        var original: [String: UndoItem] = [:]
        var working: [String: UndoItem] = [:]
        // Each file's permissions as its op carries them, for one made where
        // nothing is (#961).
        var permissions: [String: String] = [:]
        var inTheWay: [String] = []
        var missingContentPath: String? = nil
        // Paths whose content is missing from the list: a later op on one
        // cannot be judged, because what the earlier op would have left
        // there is unknown (the review of U2a, LOW 2).
        var pathsWithMissingContent: Set<String> = []
        var recomputes: [UndoOp] = []
        var wholeTargets: [UndoSwapTarget] = []
        var cannotTellPath: String? = nil
        // A web host's leg whose version before could not be read (Round 34
        // number 3).
        var beforeUnknownTarget: String? = nil
        var leftApart: [String] = []
        let groupStaysApart: Bool = leavesApart && UndoCheck.aWebsiteRecordIsChangedSince(
            ordered, direction: direction, root: root, places: places
        )
        // U4b (opKinds.wholeOps' order): each edit named inside a move's new
        // place, after the move in the step, is carried by that move. Going
        // forward it is judged where the file is before the move and made
        // after it; going back it is taken back first, and the move is
        // judged as if it were.
        let carriers: [String: UndoOp] = UndoCheck.carriers(in: ops)
        var movingNow: Set<String> = []
        var stagedAtItsTurn: Set<String> = []
        var leadingTargets: [UndoSwapTarget] = []
        // Each web host's leg to set, made before anything else of the step
        // (#1071 D4a, `undo.deployStep.order`).
        var websiteTargets: [UndoSwapTarget] = []
        // Each folder destination's leg (#1071 D4b): after the web hosts'
        // legs, before anything in the course.
        var folderTargets: [UndoSwapTarget] = []

        for op in ordered {
            guard let kind = op.knownKind else {
                // Never guessed at: a step this version cannot read is not
                // undone or redone (the director's ruling 1).
                return .refused(.notReadable)
            }
            if kind == .recompute {
                recomputes.append(op)
                continue
            }
            // The store's pictures stay held whichever way the step goes
            // (#899 U5d): judged as it is, never in the way, nothing to do.
            if kind == .storeHeld {
                continue
            }
            // A course's contents replaced in place (#899 u7-5a) are judged
            // and moved by `UndoReplaceContents` alone, through the one
            // staged swap of a restore, never as a target here.
            if kind == .replaceContents {
                continue
            }
            // Every place it names still inside the working folder, links
            // resolved: a folder on its path replaced by a link to outside
            // since the step was made is a change since, judged here before
            // anything is read through it (the second hard review of U2b,
            // MEDIUM 2). changedSince rather than cannotTell: the place was
            // read, and it is no longer the teacher's folder. The refusal
            // names the place that now leads out, the one that changed, never
            // the other side of a move, which is as the step left it (U4b's
            // `placeAsFound` names a moved item only when the item itself is
            // what changed).
            if let placeLeavingTheFolder = UndoCheck.placeLeavingTheFolder(op, root: root) {
                if !inTheWay.contains(placeLeavingTheFolder) {
                    inTheWay.append(placeLeavingTheFolder)
                }
                continue
            }
            if kind == .external, let target = op.target, UndoDeployStep.isWebsiteTarget(target) {
                // A web host's leg (#1071 D4a): its live version read from
                // the host first, judged by D2's rows; set FIRST in the swap
                // (`undo.deployStep.order`).
                // A first deploy (before null): its Undo stands the one
                // page in (#1071 D4d), and its Redo is judged against that
                // page, from the step's lines.
                let stoodIn: UndoJSON? = UndoCheck.stoodIn(target, ofStep: ownSeq, journal: journal, places: places)
                guard let verdict = UndoCheck.websiteVerdict(
                    of: op, target: target, direction: direction, places: places, stoodIn: stoodIn
                ) else {
                    // The host did not answer: refused, the list kept.
                    if cannotTellPath == nil {
                        cannotTellPath = target
                    }
                    continue
                }
                switch verdict {
                case .alreadyBack, .alreadyRedone:
                    continue
                case .changedSince:
                    if !inTheWay.contains(target) {
                        inTheWay.append(target)
                    }
                    continue
                case .beforeUnknown:
                    // Round 34 number 3: refused with its own words after
                    // any change since is reported.
                    if beforeUnknownTarget == nil {
                        beforeUnknownTarget = target
                    }
                    continue
                case .canUndo, .canRedo:
                    let wanted: UndoJSON? = direction == .backward ? op.valueBefore : op.valueAfter
                    var expected: UndoJSON? = direction == .backward ? op.valueAfter : op.valueBefore
                    if direction == .forward && op.valueBefore == .null {
                        expected = stoodIn
                    }
                    websiteTargets.append(UndoSwapTarget(
                        url: URL(fileURLWithPath: "/"),
                        relativePath: target,
                        change: .setExternal(target: target, expected: expected, value: wanted)
                    ))
                    continue
                }
            }
            if kind == .folderDeploy {
                // A folder destination's leg (#1071 D4b): every file the
                // deploy wrote, replaced or removed judged where it is.
                let destination: String = op.destination ?? ""
                switch UndoFolderDeploy.verdict(op, direction: direction, root: root) {
                case .alreadyThere:
                    break
                case .changedSince:
                    if !inTheWay.contains(destination) {
                        inTheWay.append(destination)
                    }
                case .cannotTell:
                    // Its disk not connected: never judged changed since.
                    if cannotTellPath == nil {
                        cannotTellPath = destination
                    }
                case .canMove:
                    folderTargets.append(UndoSwapTarget(
                        url: URL(fileURLWithPath: destination, isDirectory: true),
                        relativePath: destination,
                        change: .folderDeploy(op: op, root: root, direction: direction, mover: journal.folderMover)
                    ))
                }
                continue
            }
            if op.isWhole {
                var overridingTo: [String: UndoItem] = [:]
                var overridingFrom: [String: UndoItem] = [:]
                var carriesEdits: Bool = false
                if let to = op.to {
                    for (_, carrier) in carriers where carrier == op {
                        carriesEdits = true
                    }
                    // The step's own staged files and kept originals inside
                    // the folder, on either side, are never its content
                    // (the part-two review's M1), in both directions.
                    if carriesEdits, let ownSeq, let from = op.from {
                        overridingTo = UndoSwap.stepsOwnFilesInside(UndoPlacePath.url(root: root, relative: to), seq: ownSeq)
                        overridingFrom = UndoSwap.stepsOwnFilesInside(UndoPlacePath.url(root: root, relative: from), seq: ownSeq)
                        if op.isCaseOnlyMove {
                            for (inside, item) in overridingFrom {
                                overridingTo[inside] = item
                            }
                            overridingFrom = overridingTo
                        }
                    }
                    for (path, carrier) in carriers where carrier == op {
                        if direction == .backward, let item = working[path], let inside = UndoOp.partInside(to, of: path) {
                            overridingTo[inside] = item
                            if op.isCaseOnlyMove {
                                overridingFrom[inside] = item
                            }
                        }
                    }
                }
                let state: UndoOpState
                if let pair = UndoOp.replacementPair(holding: op, in: ops) {
                    // u7-7a: both ops of a replacement pair are judged by
                    // the one place they share, so the folder made is made
                    // where the folder taken out leaves the place free.
                    state = UndoCheck.replacementPairState(
                        removal: pair.removal, creation: pair.creation, root: root, places: places, journal: journal
                    )
                } else {
                    state = UndoCheck.wholeState(
                        of: op, root: root, places: places, overridingTo: overridingTo, overridingFrom: overridingFrom,
                        journal: journal
                    )
                }
                let verdict: UndoCheckVerdict = UndoCheck.verdict(for: state, direction: direction)
                if verdict == .alreadyBack || verdict == .alreadyRedone {
                    continue
                }
                if verdict == .cannotTell {
                    if cannotTellPath == nil {
                        cannotTellPath = op.placeAsFound(going: direction)
                    }
                    continue
                }
                if groupStaysApart && kind == .moveApart {
                    leftApart.append(op.placeName)
                    continue
                }
                var cannotGoBack: Bool = verdict == .changedSince
                if !cannotGoBack, op.knownKind == .external, let target = op.target {
                    let wanted: UndoJSON? = direction == .backward ? op.valueBefore : op.valueAfter
                    cannotGoBack = !places.canSet(target, wanted)
                }
                if cannotGoBack {
                    if leavesApart && op.standsApart {
                        leftApart.append(op.placeName)
                        continue
                    }
                    if !inTheWay.contains(op.placeAsFound(going: direction)) {
                        inTheWay.append(op.placeAsFound(going: direction))
                    }
                    continue
                }
                let wholeOrNil: UndoSwapTarget?
                do {
                    wholeOrNil = try UndoCheck.wholeTarget(
                        op, direction: direction, root: root, journal: journal, takingIn: takingIn
                    )
                } catch {
                    return .listUnreadable
                }
                guard let target = wholeOrNil else {
                    if missingContentPath == nil {
                        missingContentPath = op.placeName
                    }
                    continue
                }
                if carriesEdits && direction == .forward, let to = op.to {
                    movingNow.insert(to)
                    leadingTargets.append(target)
                    continue
                }
                wholeTargets.append(target)
                continue
            }
            if groupStaysApart && op.goesWithTheWebsiteRecords {
                continue
            }
            guard let path = op.path else {
                return .refused(.notReadable)
            }
            if original[path] == nil {
                var readPath: String = path
                if let carrier = carriers[path], let from = carrier.from, let to = carrier.to, movingNow.contains(to) {
                    readPath = UndoOp.placeBeforeTheMove(path, from: from, to: to)
                    stagedAtItsTurn.insert(path)
                }
                let item: UndoItem = UndoItem.read(at: UndoPlacePath.url(root: root, relative: readPath))
                original[path] = item
                working[path] = item
                pathsInOrder.append(path)
            }
            if pathsWithMissingContent.contains(path) {
                continue
            }
            let current: UndoItem = working[path] ?? .absent
            let state: UndoOpState = UndoCheck.state(of: op, in: current)
            let verdict: UndoCheckVerdict = UndoCheck.verdict(for: state, direction: direction)
            if verdict == .alreadyBack || verdict == .alreadyRedone {
                continue
            }
            if verdict == .cannotTell {
                if cannotTellPath == nil {
                    cannotTellPath = path
                }
                pathsWithMissingContent.insert(path)
                continue
            }
            if verdict == .changedSince {
                if !inTheWay.contains(path) {
                    inTheWay.append(path)
                }
                continue
            }
            let movedOrNil: UndoItem?
            do {
                movedOrNil = try UndoCheck.moved(op, from: current, direction: direction, journal: journal)
            } catch {
                // Content that is there and cannot be read: the list is
                // unreadable for this attempt, never content missing.
                return .listUnreadable
            }
            guard let moved = movedOrNil else {
                if kind != .writeFile {
                    // As the step left it, yet it cannot be placed (the
                    // front matter block a line lives in is gone, a hunk or
                    // a member that cannot be put back exactly): the page
                    // was changed by hand since, never content missing from
                    // the list (ruling 13; the Fable sweep of U1, F2).
                    if !inTheWay.contains(path) {
                        inTheWay.append(path)
                    }
                    continue
                }
                // A blob the list no longer holds: put back from the kept
                // original beside the page when its hash is the one wanted.
                let wanted: String? = direction == .backward ? op.beforeSha : op.afterSha
                if let wanted, let kept = keptOriginal?(path, wanted) {
                    let otherSha: String? = direction == .backward ? op.afterSha : op.beforeSha
                    keptOriginalUsed?(UndoKeptOriginalUse(path: path, kept: kept, otherSha: otherSha, outgoing: current))
                    working[path] = .file(kept)
                    permissions[path] = op.permissions
                    continue
                }
                // None matches. The check goes on, so every page in the way
                // is reported first.
                if missingContentPath == nil {
                    missingContentPath = path
                }
                pathsWithMissingContent.insert(path)
                continue
            }
            working[path] = moved
            permissions[path] = op.permissions
        }

        if let first = inTheWay.first {
            return .refused(.changedSince(firstPath: first, others: inTheWay.count - 1))
        }
        if let beforeUnknownTarget {
            return .refused(.websiteBeforeUnknown(target: beforeUnknownTarget))
        }
        if let cannotTellPath {
            return .refused(.cannotTellNow(path: cannotTellPath))
        }
        if let missingContentPath {
            return .refused(.contentMissing(path: missingContentPath))
        }

        // The web hosts' legs first, in the step's op order both ways
        // (#1071 D4a): a host that cannot be reached or turns the roll-back
        // down stops the move before anything in the course is touched.
        // `ordered` is already reversed for an Undo (the swap's own rule:
        // the last op first), so reversing these legs again puts them back
        // in the step's op order, which `undo.deployStep.order` asks for in
        // both directions.
        var targets: [UndoSwapTarget] = []
        if direction == .backward {
            var index: Int = websiteTargets.count - 1
            while index >= 0 {
                targets.append(websiteTargets[index])
                index -= 1
            }
        } else {
            for target in websiteTargets {
                targets.append(target)
            }
        }
        for target in folderTargets {
            targets.append(target)
        }
        // Going forward, a move that carries edits goes in before them.
        for target in leadingTargets {
            targets.append(target)
        }
        for path in pathsInOrder {
            let before: UndoItem = original[path] ?? .absent
            let after: UndoItem = working[path] ?? .absent
            if before == after {
                continue
            }
            targets.append(UndoSwapTarget(
                url: UndoPlacePath.url(root: root, relative: path),
                place: UndoPlacePath.join(root: root.path, relative: path),
                relativePath: path,
                expected: before.data,
                replacement: after.data,
                permissions: permissions[path],
                stagesAtItsTurn: stagedAtItsTurn.contains(path)
            ))
        }
        for target in wholeTargets {
            targets.append(target)
        }
        return .ready(targets: targets, recomputes: recomputes, leftApart: leftApart)
    }

    /// The first of an op's places (`UndoOp.pathsNamed`: path, from, to)
    /// that no longer stays inside the working folder, links resolved, or
    /// nil when every one does. The one place a leaves-the-folder refusal
    /// names, at the plan and again just before each change
    /// (`undo.rule.stagedThenSwapped`; U4b2-2).
    static func placeLeavingTheFolder(_ op: UndoOp, root: URL) -> String? {
        for place in op.pathsNamed {
            if !UndoPlaces.staysInside(root, place, namedBy: op) {
                return place
            }
        }
        return nil
    }

    /// A file's own `move` (by its `sha`): the one move whose places
    /// `placeLeft` and `placeFilled` name. Never a folder's, a
    /// capitalisation-only one, a link's, a `moveApart` or a `setAside`.
    static func handsOverAsAMove(_ op: UndoOp) -> Bool {
        if op.knownKind != .move || op.listingSha != nil || op.isCaseOnlyMove {
            return false
        }
        return op.sha != nil
    }

    /// The place an op leaves: a file's move's `from`, or a removed
    /// file's path.
    static func placeLeft(by op: UndoOp) -> String? {
        if UndoCheck.handsOverAsAMove(op) {
            return op.from
        }
        if op.knownKind == .writeFile && op.afterSha == nil && op.beforeSha != nil {
            return op.path
        }
        return nil
    }

    /// The place an op fills: a file's move's `to`, or a new file's
    /// path.
    static func placeFilled(by op: UndoOp) -> String? {
        if UndoCheck.handsOverAsAMove(op) {
            return op.to
        }
        if op.knownKind == .writeFile && op.beforeSha == nil && op.afterSha != nil {
            return op.path
        }
        return nil
    }

    /// Each edit's path a move of the step carries (`UndoOp.moveCarries`,
    /// the edit after the move), with that move.
    static func carriers(in ops: [UndoOp]) -> [String: UndoOp] {
        var found: [String: UndoOp] = [:]
        var index: Int = 0
        while index < ops.count {
            let move: UndoOp = ops[index]
            var later: Int = index + 1
            while later < ops.count {
                let edit: UndoOp = ops[later]
                if let path = edit.path, UndoOp.moveCarries(move, edit) {
                    found[path] = move
                }
                later += 1
            }
            index += 1
        }
        return found
    }

    /// Whether any `moveApart` op of a step (a website record) is changed
    /// since, judged as `plan` judges it: the one test that leaves the whole
    /// group apart.
    static func aWebsiteRecordIsChangedSince(
        _ ops: [UndoOp], direction: UndoDirection, root: URL, places: UndoExternalPlaces
    ) -> Bool {
        for op in ops where op.knownKind == .moveApart {
            var leavesTheFolder: Bool = false
            for place in op.pathsNamed where !UndoPlaces.staysInside(root, place, namedBy: op) {
                leavesTheFolder = true
            }
            if leavesTheFolder {
                continue
            }
            let state: UndoOpState = UndoCheck.wholeState(of: op, root: root, places: places)
            if UndoCheck.verdict(for: state, direction: direction) == .changedSince {
                return true
            }
        }
        return false
    }

    /// The content after moving one op one way, or nil when a blob it needs
    /// is missing or the text cannot be read or placed.
    /// Throws when a blob it needs is there and cannot be read.
    static func moved(_ op: UndoOp, from item: UndoItem, direction: UndoDirection, journal: UndoJournal) throws -> UndoItem? {
        switch op.knownKind {
        case .writeFile:
            let wanted: String? = direction == .backward ? op.beforeSha : op.afterSha
            guard let wanted else {
                return .absent
            }
            guard let data = try journal.blobContent(sha: wanted) else {
                return nil
            }
            return .file(data)
        case .editLine:
            guard let data = item.data, let text = UndoText.decode(data) else {
                return nil
            }
            let from: String? = direction == .backward ? op.after : op.before
            let to: String? = direction == .backward ? op.before : op.after
            guard let moved = UndoLineOps.moving(op, from: from, to: to, in: text) else {
                return nil
            }
            return .file(Data(moved.utf8))
        case .replaceText:
            return UndoHunk.moved(op, from: item, direction: direction)
        case .editJSON:
            return UndoJSONMember.moved(op, from: item, direction: direction)
        case .recompute, .move, .moveApart, .setAside, .createTree, .removeTree, .external, .trash, .storeHeld, .replaceContents, .folderDeploy, .none:
            return item
        }
    }

    /// The one change a move, a tree or an external op makes going this
    /// way, or nil when content it needs is missing from the list. Throws
    /// when content it needs is there and cannot be read.
    ///
    /// `takingIn` names, by path, each `createTree` made going forward by
    /// renaming a folder already on the disk onto its place (#899 U4c-1);
    /// its files' blobs are checked held, never read into memory.
    static func wholeTarget(
        _ op: UndoOp, direction: UndoDirection, root: URL, journal: UndoJournal, takingIn: [String: URL] = [:]
    ) throws -> UndoSwapTarget? {
        switch op.knownKind {
        case .move, .moveApart, .setAside:
            guard let from = op.from, let to = op.to else {
                return nil
            }
            let source: String = direction == .backward ? to : from
            let destination: String = direction == .backward ? from : to
            return UndoSwapTarget(
                url: UndoPlacePath.url(root: root, relative: destination),
                place: UndoPlacePath.join(root: root.path, relative: destination),
                relativePath: destination,
                change: .moveHere(from: UndoPlacePath.url(root: root, relative: source), fromPath: source, op: op)
            )
        case .createTree, .removeTree:
            guard let path = op.path, let listingSha = op.listingSha else {
                return nil
            }
            let makes: Bool = (op.knownKind == .createTree) == (direction == .forward)
            let url: URL = UndoPlacePath.url(root: root, relative: path)
            // Made on the String, with the op's bytes (#899 U4d-0a).
            let place: String = UndoPlacePath.join(root: root.path, relative: path)
            // How the folder is listed, from the op's path alone (#899 U4c-5).
            let rule: UndoTreeListing.Rule = UndoTreeListing.Rule.forPlace(path)
            // Whether the folder is made or taken out, the list must hold
            // everything needed to make it: a folder is never taken out
            // unless the list can put it back (the hard review of U2b, HIGH 2).
            guard let listingData = try journal.blobContent(sha: listingSha),
                  let listing = UndoTreeListing.parse(listingData), listing.sha == listingSha else {
                return nil
            }
            if op.heldBy != nil {
                // Held by a zip (#899 u7-2): the list holds the listing
                // alone. Made by ONE rename of the folder the zip gave,
                // unzipped and checked beside the place
                // (`UndoHeldByZip.unpack`), never unzipped in place; taken
                // out as any folder is, judged by its listing.
                if makes {
                    guard let stagedFolder = takingIn[path] else {
                        return nil
                    }
                    return UndoSwapTarget(url: url, place: place, relativePath: path, change: .takeInTree(from: stagedFolder, listingSha: listingSha, rule: rule))
                }
                let heldMade: UndoMadeTree = UndoMadeTree.picking(listing, from: [:])
                return UndoSwapTarget(url: url, place: place, relativePath: path, change: .takeTree(listingSha: listingSha, rule: rule, made: heldMade))
            }
            if makes && direction == .forward, let stagedFolder = takingIn[path] {
                for file in listing.files where !FileManager.default.fileExists(atPath: journal.blobURL(sha: file.sha).path) {
                    return nil
                }
                return UndoSwapTarget(url: url, place: place, relativePath: path, change: .takeInTree(from: stagedFolder, listingSha: listingSha, rule: rule))
            }
            var contents: [String: Data] = [:]
            for file in listing.files {
                guard let data = try journal.blobContent(sha: file.sha) else {
                    return nil
                }
                contents[file.path] = data
            }
            if !makes {
                // Judged by what it was made with (#899 U4c-8a).
                let made: UndoMadeTree = UndoMadeTree.picking(listing, from: contents)
                return UndoSwapTarget(url: url, place: place, relativePath: path, change: .takeTree(listingSha: listingSha, rule: rule, made: made))
            }
            return UndoSwapTarget(url: url, place: place, relativePath: path, change: .makeTree(listing, contents: contents))
        case .trash:
            // One rename of that very file, between the path and the Trash
            // place, never a new trash call (#899 U5a).
            guard let path = op.path, let resultingPath = op.resultingPath else {
                return nil
            }
            let inTheFolder: String = UndoPlacePath.join(root: root.path, relative: path)
            let source: String = direction == .backward ? resultingPath : inTheFolder
            let destination: String = direction == .backward ? inTheFolder : resultingPath
            return UndoSwapTarget(
                url: UndoPlacePath.url(forPath: destination),
                place: destination,
                relativePath: path,
                change: .trashRename(from: source, op: op, makesItsFolder: direction == .backward)
            )
        case .external:
            guard let target = op.target else {
                return nil
            }
            let expected: UndoJSON? = direction == .backward ? op.valueAfter : op.valueBefore
            let wanted: UndoJSON? = direction == .backward ? op.valueBefore : op.valueAfter
            return UndoSwapTarget(
                url: URL(fileURLWithPath: "/"),
                relativePath: target,
                change: .setExternal(target: target, expected: expected, value: wanted)
            )
        default:
            return nil
        }
    }
}

/// One page a check puts back from a kept original (`UndoCheck.plan`'s
/// `keptOriginalUsed`): the content taken from it, and what the page holds
/// at that op, which the swap sets aside and the other direction needs.
nonisolated struct UndoKeptOriginalUse: Equatable, Sendable {

    // MARK: - Stored properties

    /// The page, relative to the working folder.
    let path: String

    /// The kept original's bytes, which hash to what this direction wants.
    let kept: Data

    /// The hash the other direction wants there (nil: no file).
    let otherSha: String?

    /// What the page holds at this op, before the kept original goes in.
    let outgoing: UndoItem
}

/// What a put-back from kept originals could not write back into the list
/// (`UndoRecovery.storeWhatKeptOriginalsGive`).
nonisolated struct UndoWhatTheListCouldNotTake: Equatable, Sendable {

    // MARK: - Stored properties

    /// The pages whose outgoing content (what the other direction needs)
    /// the list did not take: the swap keeps it beside them.
    let outgoingOf: [String]

    /// The hashes of kept originals' bytes the list did not take: no tidy
    /// removes a kept original holding them, even once its page holds the
    /// same bytes (the second review of U3c, MEDIUM).
    let keptOriginalsHolding: Set<String>

    // MARK: - Computed properties

    /// Whether the list took everything.
    var isEmpty: Bool {
        return outgoingOf.isEmpty && keptOriginalsHolding.isEmpty
    }
}

/// What a check found.
nonisolated enum UndoPlan: Equatable, Sendable {
    /// `leftApart`: the places of ops that stand apart and are left where
    /// they are (`UndoCheck.plan`'s `leavesApart`), in the order judged.
    case ready(targets: [UndoSwapTarget], recomputes: [UndoOp], leftApart: [String])
    case refused(UndoRefusal)
    /// Content the step needs is there and cannot be read (a failing disk):
    /// refused for this attempt, the list left as it is.
    case listUnreadable
}

/// One change to make: a file's content swapped (what it must still hold,
/// and what goes in its place; nil: it is removed), or one of a whole op's
/// changes.
nonisolated struct UndoSwapTarget: Equatable, Sendable {

    // MARK: - Stored properties

    let url: URL

    /// The place as a String path whose UTF-8 is the name's bytes (#899
    /// U4d-0a, `undo.namesAreBytes`): every new entry the swap makes at the
    /// target (a missing folder above it, the rename in) is made on this,
    /// never on `url`, which re-spells a name built from a String. `url.path`
    /// when not given, which is the caller's own bytes for a URL made by
    /// `UndoPlacePath.url(forPath:)` or read from a listing.
    let place: String

    let relativePath: String

    let expected: Data?

    let replacement: Data?

    let change: UndoSwapChange

    /// The permissions the file is made with when nothing is at the place
    /// (#961), as `UndoFilePermissions` spells them; nil for the plain ones.
    /// A file written over keeps its own.
    let permissions: String?

    /// A file inside a folder this same swap moves in first (U4b): staged at
    /// its turn, once the move has gone in, never beforehand, when its
    /// folder is not there yet.
    let stagesAtItsTurn: Bool

    // MARK: - Computed properties

    /// `place` as a URL that keeps its bytes in `.path` (#899 U4d-0b): what
    /// every rename onto the target, and every staged, kept or visible name
    /// beside it, is made from. No URL derived from it keeps them.
    var placeURL: URL {
        return UndoPlacePath.url(forPath: place)
    }

    // MARK: - Initializer

    init(
        url: URL, place: String? = nil, relativePath: String, expected: Data?, replacement: Data?,
        permissions: String? = nil, stagesAtItsTurn: Bool = false
    ) {
        self.url = url
        self.place = place ?? url.path
        self.relativePath = relativePath
        self.expected = expected
        self.replacement = replacement
        self.change = .file
        self.permissions = permissions
        self.stagesAtItsTurn = stagesAtItsTurn
    }

    init(url: URL, place: String? = nil, relativePath: String, change: UndoSwapChange) {
        self.url = url
        self.place = place ?? url.path
        self.relativePath = relativePath
        self.expected = nil
        self.replacement = nil
        self.change = change
        self.permissions = nil
        self.stagesAtItsTurn = false
    }
}

/// The kinds of change a swap makes.
nonisolated enum UndoSwapChange: Equatable, Sendable {
    /// A file's content swapped: staged beside it, then renamed in.
    case file
    /// The item at `from` renamed onto the target, which must be free: one
    /// rename that never replaces (a move, either way). Re-checked as a pair
    /// first.
    case moveHere(from: URL, fromPath: String, op: UndoOp)
    /// A folder made with every file in it: built beside its place under a
    /// staged name, then renamed in, never over anything.
    case makeTree(UndoTreeListing, contents: [String: Data])
    /// A folder whose listing must still be this taken out: renamed aside
    /// under a staged name (its content is in the list), removed once every
    /// change has gone in. `rule` is how its listing is read (#899 U4c-5).
    /// `made`, when given, is what it was made with: the folder must still
    /// be as made by `UndoTreeListing.isAsMade` (#899 U4c-8a); without it,
    /// its listing must hash to `listingSha`.
    case takeTree(listingSha: String, rule: UndoTreeListing.Rule, made: UndoMadeTree? = nil)
    /// A folder already made on disk under a staged name (#899 U4c-1: a
    /// course setup.sh has just built) renamed from `from` onto its free
    /// place, one rename that never replaces, while its listing still
    /// hashes to `listingSha`, read by `rule` (#899 U4c-5). Refused, it
    /// stays at `from`, untouched.
    case takeInTree(from: URL, listingSha: String, rule: UndoTreeListing.Rule)
    /// An external target set (nil: removed), which must still hold
    /// `expected`.
    case setExternal(target: String, expected: UndoJSON?, value: UndoJSON?)
    /// A folder destination's files exchanged with the step's held place
    /// (#1071 D4b, `UndoFolderDeploy`), judged again just before.
    case folderDeploy(op: UndoOp, root: URL, direction: UndoDirection, mover: UndoFolderMover)
    /// A `trash` op's file renamed from `from` (an absolute path: the Trash
    /// place or its place in the working folder) onto the target, one
    /// rename that never replaces, re-checked as a pair first: the file
    /// with the op's identity at `from`, nothing at the target (#899 U5a).
    /// `makesItsFolder` only going back into the working folder.
    case trashRename(from: String, op: UndoOp, makesItsFolder: Bool)
}

/// How a swap went.
nonisolated enum UndoSwapResult: Equatable, Sendable {
    case swapped
    case refused(UndoRefusal)
    /// Refused, and the swaps already made could not all be reversed: a
    /// file may hold the new content while its original sits beside it
    /// under a staged name. Never closed `failed`: the step is left IN
    /// FLIGHT, so recovery settles it from the content once this process is
    /// gone (`undo.rule.recovery`; the Windows W3 review's finding, matched
    /// here). The refusal is the one that stopped the swap; no new word.
    /// `keptOriginals` names each kept original left beside its page (its
    /// staged name, in the page's own folder): the only copy of what that
    /// page held, which no tidy removes while it differs from the page.
    case notPutBack(UndoRefusal, keptOriginals: [String])
    /// A test stopped it at a kill point, leaving everything as it was.
    case stoppedByATest
}

/// Staged, then swapped (plan 3.2, Windows' fact 5).
///
/// Every new content is written BESIDE its target first, under a name that
/// says which step it belongs to, and only when all are written are they
/// swapped in, one rename each. Before each swap the target is read again
/// and must still hold what the check saw; the original is kept under a
/// second name (a hard link, so its bytes, mode and owner are the original's
/// own) until every swap has gone in. If one cannot go in, the swaps already
/// made are reversed from those originals and nothing of the step is left.
/// A rename either happened or did not, so a process that dies part way
/// leaves each file wholly old or wholly new, and recovery settles the rest.
///
/// U2's whole ops fit the same shape: a folder to make is built beside its
/// place and renamed in; a folder to take out is renamed aside and removed
/// at the end; a move is one rename that never replaces; an external target
/// goes in with them, after every file's content and in the step's order,
/// re-read just before it is set.
nonisolated enum UndoSwap {

    // MARK: - Stored properties

    /// The part of a staged file's name that says it is Plantoir's.
    static let stagedMarker: String = ".plantoir-undo-"

    // MARK: - Functions

    ///
    /// `leaveApart` is given by an Undo or a Redo only (never by making a
    /// step, nor by recovery): an external target that stands apart (a
    /// deploy set for later) and that cannot be set at the swap, because
    /// launchd refused it or it no longer holds what the check saw, is then LEFT as it is and handed to
    /// `leaveApart`, and the rest of the swap goes on, exactly as a marker
    /// is left apart (the review of U3b, LOW 3): one label that stays
    /// loaded must never block its step, and every step under it, for good.
    ///
    /// `unlocksPlantoirsOwn` is given by an Undo or a Redo only, as
    /// `leaveApart` is (ruling 220.5): a file of Plantoir's own whose lock
    /// refused its change is unlocked and the change tried once more; if the
    /// swap is then refused and put back, that file is locked again
    /// (`UndoLockedFile`).
    static func swap(
        _ targets: [UndoSwapTarget],
        label: String,
        places: UndoExternalPlaces = UndoAppPlaces(),
        root: URL? = nil,
        keepingTheOriginalsOf keptPaths: Set<String> = [],
        unlocksPlantoirsOwn: Bool = false,
        leaveApart: ((String) -> Void)? = nil,
        startsAtTheNextLogin: ((String) -> Void)? = nil
    ) -> UndoSwapResult {
        var staged: [URL?] = []
        var originals: [URL?] = []
        var swapsMade: Int = 0
        // The externals left apart at the swap: nothing of theirs to reverse.
        var leftApartAt: Set<Int> = []
        // Each file of Plantoir's own unlocked for its change, by the
        // change's place in the list (ruling 220.5).
        var unlocked: [Int: URL] = [:]
        // A deploy's folder left part moved by its own refused put-back or
        // exchange-back (#1111 part a2): the step stays in flight.
        var aFolderLeftPartWay: Bool = false
        // Each folder this swap made for a place that had none (a moved
        // record's kept folder, a new page's folder), deepest last: removed
        // again, when empty, by a swap that is refused (the review of U3b,
        // LOW 4: a refused step left an empty kept folder behind).
        var foldersMade: [String] = []
        // The error number the last staging write was turned down with (0
        // when none was given): a full disk (Round 33 number 1, #899 Mac A),
        // a locked or read-only place (Round 38 number 9), so Edit > Undo
        // can say which (the re-review of Mac E, MEDIUM 1).
        var stagingFailure: Int32 = 0
        // U4b2-10: each folder a moved folder's last look left out (one the
        // step's carried edits made, holding nothing of the content), where
        // it is once moved, deepest first: removed, when empty, once every
        // swap has gone in and the tidy has run.
        var foldersLeftOutOfAMove: [URL] = []

        /// Makes the folder a place goes in, noting each level it made, by
        /// `mkdir` on the place's String, so each new folder has exactly
        /// the bytes of its name (#899 U4d-0a). False when the folder is
        /// still not there, with `errno` saying why.
        @discardableResult
        func makeTheFolder(for place: String) -> Bool {
            var made: [String] = []
            let isThere: Bool = UndoPlacePath.makeFolders(UndoPlacePath.parent(of: place), made: &made)
            let failure: Int32 = errno
            for folder in made {
                foldersMade.append(folder)
            }
            // For the caller, whatever the lines above did to it.
            errno = failure
            return isThere
        }

        /// Puts what is at `from` at `place` by the rename that never
        /// replaces, making the folder it goes in first: nil when it went.
        /// A disk too full to make that folder is said as a full disk: the
        /// rename after it would only say that there is no such folder (#1068).
        func putInPlace(_ from: String, at place: String, namedAs path: String) -> UndoRefusal? {
            if !makeTheFolder(for: place) {
                let failure: Int32 = errno
                if FullDisk.isWhat(failure) {
                    return UndoSwap.refusal(forAFailedPlacingOf: path, failure: failure)
                }
            }
            if !UndoPlacePath.renameExclusively(from, onto: place) {
                return UndoSwap.refusal(forAFailedPlacingOf: path, failure: errno)
            }
            return nil
        }

        /// Removes every folder `makeTheFolder` made that is still empty,
        /// deepest first. `rmdir` never removes a folder with anything in it.
        func removeTheFoldersMade() {
            var index: Int = foldersMade.count - 1
            while index >= 0 {
                _ = rmdir(foldersMade[index])
                index -= 1
            }
            foldersMade = []
        }

        /// Writes a file's new content beside it under this swap's staged
        /// name: the staged URL, or nil (with anything part-made removed)
        /// when the disk is full or the folder will not take a new file.
        func stageAFile(_ target: UndoSwapTarget, at targetIndex: Int, replacement: Data) -> URL? {
            let stagedURL: URL = UndoSwap.besideURL(for: target.placeURL, label: label, role: "new")
            var mode: mode_t = UndoFilePermissions.mode(of: target.permissions) ?? UndoFilePermissions.plain
            var information: stat = stat()
            let found: Int32 = target.url.withUnsafeFileSystemRepresentation { path in
                guard let path else {
                    return -1
                }
                return stat(path, &information)
            }
            if found == 0 {
                mode = information.st_mode & 0o7777
            }
            stagingFailure = 0
            do {
                if !makeTheFolder(for: target.place) {
                    throw UndoJournalError.couldNotStoreContent(errno)
                }
                try? FileManager.default.removeItem(at: stagedURL)
                if UndoKillPoints.stagingWriteFailsAt?(targetIndex) == true {
                    // As a full disk does: the exclusive create makes the
                    // file, then writing into it fails.
                    try UndoFiles.writeDurably(Data(), to: stagedURL, mode: mode)
                    throw UndoJournalError.couldNotStoreContent(ENOSPC)
                }
                try UndoFiles.writeDurably(replacement, to: stagedURL, mode: mode)
                return stagedURL
            } catch {
                // The exclusive create may have made the file before the
                // write failed (the Fable sweep of U1, F1): it is this
                // swap's own, so it goes with every other staged file.
                // Staging writes a NEW file, which no other program can be
                // holding, so this is never `fileIsInUse`: the disk is full
                // or the folder will not take a new file.
                stagingFailure = UndoSwap.stagingErrorNumber(of: error)
                _ = UndoSwap.removeStaged(stagedURL)
                return nil
            }
        }

        /// What this swap has made or kept inside the place `folder`
        /// (staged files and kept originals), relative to it, as absent:
        /// a move's pair is judged without them (U4b).
        func ownFilesInside(_ folder: URL) -> [String: UndoItem] {
            var found: [String: UndoItem] = [:]
            for url in staged + originals {
                // Inside as `moveCarries` judges it (`UndoOp.partInside`,
                // without regard to case: U4b2-9).
                if let url, let inside = UndoOp.partInside(folder.path, of: url.path), !inside.isEmpty {
                    found[inside] = .absent
                }
            }
            return found
        }

        /// After a folder moved from `old` to `new`: every staged file and
        /// kept original of this swap inside it is named at its new place.
        func followTheMove(from old: URL, to new: URL) {
            // Inside as `moveCarries` judges it (`UndoOp.partInside`,
            // without regard to case: U4b2-9).
            var position: Int = 0
            while position < staged.count {
                if let url = staged[position], let inside = UndoOp.partInside(old.path, of: url.path), !inside.isEmpty {
                    staged[position] = UndoPlacePath.url(root: new, relative: inside)
                }
                position += 1
            }
            position = 0
            while position < originals.count {
                if let url = originals[position], let inside = UndoOp.partInside(old.path, of: url.path), !inside.isEmpty {
                    originals[position] = UndoPlacePath.url(root: new, relative: inside)
                }
                position += 1
            }
        }

        /// True when a test stopped it while a folder taken out was being
        /// removed, as a process that died there would stop.
        @discardableResult
        func tidy() -> Bool {
            for url in staged {
                if let url {
                    _ = UndoSwap.removeStaged(url)
                }
            }
            var originalIndex: Int = 0
            for url in originals {
                let index: Int = originalIndex
                originalIndex += 1
                guard let url else {
                    continue
                }
                // What a page held before a put-back from a kept original,
                // which the list could not take: the only copy of the
                // content the step's other direction needs, kept beside its
                // page under this swap's name (the first review of U3c,
                // MEDIUM).
                if index < targets.count, case .file = targets[index].change, keptPaths.contains(targets[index].relativePath) {
                    continue
                }
                if UndoSwap.isAFolderSetAside(url) {
                    // A folder taken out is renamed to a name recovery never
                    // puts back BEFORE it is deleted, so a delete cut short
                    // is finished, never mistaken for the teacher's folder
                    // (the fourth review of U2b, MEDIUM).
                    if UndoSwap.removeAFolderTakenOut(url) {
                        return true
                    }
                    continue
                }
                _ = UndoSwap.removeStaged(url)
            }
            return false
        }

        /// The kept originals of files still swapped: what a reversal that
        /// could not complete leaves beside its pages.
        func originalsLeft() -> [String] {
            var names: [String] = []
            var index: Int = 0
            while index < targets.count && index < originals.count {
                if case .file = targets[index].change, let original = originals[index] {
                    names.append(original.lastPathComponent)
                }
                index += 1
            }
            return names
        }

        /// Takes a folder this swap made back to `stagedURL`, from where it
        /// is removed: only while its listing is still the one the swap made
        /// (#1049). Listed at its place first, so one another program has
        /// already written in is never moved: recovery removes what is left
        /// under a staged name without looking inside (#1124). Then renamed
        /// and listed again there, as a folder taken out is. One written in
        /// between the two, or that cannot be read, goes back to its place
        /// whole and the answer is false; if its
        /// place was taken in that instant it is kept under a visible name,
        /// since recovery removes what is left under a staged one.
        func takeBackAFolderMade(_ target: UndoSwapTarget, to stagedURL: URL, listingSha: String, rule: UndoTreeListing.Rule) -> Bool {
            // This swap's own leftovers inside are not another's change: a
            // staged file not yet swapped in, and a folder made on the way
            // to a place inside, when it is empty.
            var position: Int = 0
            while position < staged.count {
                if let url = staged[position], let inside = UndoOp.partInside(target.place, of: url.path), !inside.isEmpty {
                    if UndoSwap.removeStaged(url) {
                        staged[position] = nil
                    }
                }
                position += 1
            }
            for folder in foldersMade.reversed() {
                if let inside = UndoOp.partInside(target.place, of: folder), !inside.isEmpty {
                    _ = rmdir(folder)
                }
            }
            if UndoTreeReading.read(at: target.url, rule: rule).listingSha != listingSha {
                return false
            }
            if !UndoSwap.renameExclusively(target.placeURL, onto: stagedURL) {
                return false
            }
            if UndoTreeReading.read(at: stagedURL, rule: rule).listingSha == listingSha {
                return true
            }
            if !UndoSwap.renameExclusively(stagedURL, onto: target.placeURL) {
                _ = UndoSwap.renameToAVisibleName(stagedURL, place: target.placeURL, isAPage: false, tellingFirst: { _ in })
            }
            return false
        }

        /// Locks the file unlocked for this change again, once it is back
        /// as it was: never a file another program has changed since.
        func lockAgain(at index: Int) {
            guard let file = unlocked.removeValue(forKey: index) else {
                return
            }
            if case .file = targets[index].change, UndoItem.read(at: file).data != targets[index].expected {
                return
            }
            UndoLockedFile.lockAgain(file, path: targets[index].relativePath)
        }

        /// Puts back every swap already made, newest first. False when any
        /// could not be put back (the result was ignored until the Windows
        /// W3 review: the step was then closed `failed` with a page left new
        /// and its original hidden beside it, recorded nowhere).
        func reverse() -> Bool {
            var everyOnePutBack: Bool = true
            var index: Int = swapsMade - 1
            while index >= 0 {
                let target: UndoSwapTarget = targets[index]
                let failsHere: Bool = UndoKillPoints.putBackFailsAt?(index) == true
                if leftApartAt.contains(index) {
                    index -= 1
                    continue
                }
                switch target.change {
                case .file:
                    if let original = originals[index] {
                        // A removal is put back EXCLUSIVELY: its place is
                        // free unless something was written there since,
                        // and that file is never replaced. The page stays
                        // kept beside it for recovery (`notPutBack`), as a
                        // move's reversal leaves both (review A of U4b3,
                        // MEDIUM 1). A replacement is put back only over
                        // the content this swap itself put there (#1049).
                        if !failsHere && UndoSwap.putBackAKeptOriginal(original, onto: target) {
                            originals[index] = nil
                            lockAgain(at: index)
                        } else {
                            everyOnePutBack = false
                        }
                    } else if failsHere {
                        everyOnePutBack = false
                    } else if !UndoSwap.takeAwayTheFileMade(target) {
                        everyOnePutBack = false
                    }
                case .moveHere(let from, _, _):
                    if failsHere || !UndoSwap.renameExclusively(target.placeURL, onto: from) {
                        everyOnePutBack = false
                    } else {
                        followTheMove(from: target.placeURL, to: from)
                        lockAgain(at: index)
                    }
                case .makeTree(let listing, _):
                    // Back under its staged name, removed with the rest.
                    let stagedURL: URL = UndoSwap.besideURL(for: target.placeURL, label: label, role: "new")
                    let rule: UndoTreeListing.Rule = UndoTreeListing.Rule.forPlace(target.relativePath)
                    if !failsHere && takeBackAFolderMade(target, to: stagedURL, listingSha: listing.sha, rule: rule) {
                        staged[index] = stagedURL
                    } else {
                        everyOnePutBack = false
                    }
                case .takeInTree(let stagedFolder, let listingSha, let rule):
                    // Back under the caller's own staged name, untouched.
                    if failsHere || !takeBackAFolderMade(target, to: stagedFolder, listingSha: listingSha, rule: rule) {
                        everyOnePutBack = false
                    }
                case .takeTree:
                    // Never removed by the tidy that follows: put back, or,
                    // if even that fails, left aside under its staged name.
                    if let original = originals[index] {
                        if !failsHere && UndoSwap.renameExclusively(original, onto: target.placeURL) {
                            originals[index] = nil
                        } else {
                            everyOnePutBack = false
                        }
                    }
                case .setExternal(let externalTarget, let expected, _):
                    if failsHere || !places.write(externalTarget, expected) {
                        everyOnePutBack = false
                    }
                case .trashRename(let from, _, _):
                    if failsHere || !UndoPlacePath.renameExclusively(target.place, onto: from) {
                        everyOnePutBack = false
                    }
                case .folderDeploy(let op, let folderRoot, let direction, let mover):
                    let back: UndoDirection = direction == .backward ? .forward : .backward
                    if failsHere || UndoFolderDeploy.move(op, direction: back, root: folderRoot, mover: mover) != nil {
                        everyOnePutBack = false
                    }
                }
                index -= 1
            }
            return everyOnePutBack
        }

        /// A refusal once swaps may have been made: reversed and tidied, or,
        /// when the reversal could not complete, left exactly as it stands
        /// (every kept original where recovery's tidy will find it) for
        /// recovery to settle.
        func refusedAfterSwapping(_ refusal: UndoRefusal) -> UndoSwapResult {
            // The change refused never went in, so its file is where it was.
            lockAgain(at: swapsMade)
            let refusedAt: Int = swapsMade
            let everyOnePutBack: Bool = reverse()
            if !everyOnePutBack || aFolderLeftPartWay {
                return .notPutBack(refusal, keptOriginals: originalsLeft())
            }
            tidy()
            removeTheFoldersMade()
            return .refused(whereItIsNow(refusal, refusedAt: refusedAt))
        }

        /// The refusal of a locked or read-only file, naming it where it is
        /// once the moves already made are put back: that is where the
        /// message looks at it, and where the teacher finds it.
        func whereItIsNow(_ refusal: UndoRefusal, refusedAt: Int) -> UndoRefusal {
            guard case .couldNotWrite(let refusedPath, let diskIsFull, let problem) = refusal, problem != .notTold else {
                return refusal
            }
            var path: String = refusedPath
            for target in targets.prefix(refusedAt).reversed() {
                guard case .moveHere(_, let fromPath, _) = target.change,
                      let inside = UndoOp.partInside(target.relativePath, of: path) else {
                    continue
                }
                path = inside.isEmpty ? fromPath : fromPath + "/" + inside
            }
            return .couldNotWrite(path: path, diskIsFull: diskIsFull, problem: problem)
        }

        // 1. Stage every new content beside its target.
        var stagingIndex: Int = 0
        for target in targets {
            let targetIndex: Int = stagingIndex
            stagingIndex += 1
            originals.append(nil)
            // Nothing is staged through a link that leaves the working folder
            // (the third hard review of U2b, LOW 3).
            if let root, let leadingOut = UndoSwap.placeLeadingOut(target, root: root) {
                staged.append(nil)
                tidy()
                removeTheFoldersMade()
                return .refused(.changedSince(firstPath: leadingOut, others: 0))
            }
            if case .makeTree(let listing, let contents) = target.change {
                let stagedURL: URL = UndoSwap.besideURL(for: target.placeURL, label: label, role: "new")
                // The error number the folder was turned down with, so a full
                // disk is said as one (#1068).
                var treeFailure: Int32 = 0
                var isMade: Bool = makeTheFolder(for: target.place)
                if !isMade {
                    treeFailure = errno
                }
                _ = UndoSwap.removeStaged(stagedURL)
                if isMade && UndoKillPoints.stagingWriteFailsAt?(targetIndex) == true {
                    isMade = false
                    treeFailure = ENOSPC
                }
                if isMade {
                    isMade = UndoTreeReading.make(listing, contents: contents, at: stagedURL, failure: &treeFailure)
                }
                if !isMade {
                    _ = UndoSwap.removeStaged(stagedURL)
                    staged.append(nil)
                    tidy()
                    removeTheFoldersMade()
                    return .refused(.couldNotWrite(path: target.relativePath, diskIsFull: FullDisk.isWhat(treeFailure)))
                }
                staged.append(stagedURL)
                continue
            }
            guard case .file = target.change, let replacement = target.replacement, !target.stagesAtItsTurn else {
                staged.append(nil)
                continue
            }
            guard let stagedURL = stageAFile(target, at: targetIndex, replacement: replacement) else {
                staged.append(nil)
                tidy()
                removeTheFoldersMade()
                return .refused(UndoSwap.refusal(forAFailedWriteBeside: target.relativePath, failure: stagingFailure))
            }
            staged.append(stagedURL)
        }

        // 2. Swap them in, checking each target first.
        var index: Int = 0
        while index < targets.count {
            let target: UndoSwapTarget = targets[index]
            if UndoKillPoints.stopsHere(.beforeSwap(index)) {
                return .stoppedByATest
            }
            if UndoKillPoints.fileInUseAtSwap?(index) == true {
                return refusedAfterSwapping(.fileIsInUse(path: target.relativePath))
            }
            var refusal: UndoRefusal? = nil
            // Inside the working folder, its links resolved, at the moment of
            // the change (the second hard review of U2b, MEDIUM 2): a folder
            // on the path replaced by a link since the check is a change
            // since, and nothing moves through it.
            if let root, let leadingOut = UndoSwap.placeLeadingOut(target, root: root) {
                refusal = .changedSince(firstPath: leadingOut, others: 0)
            }
            switch target.change {
            case _ where refusal != nil:
                break
            case .file:
                if target.stagesAtItsTurn, let replacement = target.replacement {
                    guard let stagedURL = stageAFile(target, at: index, replacement: replacement) else {
                        return refusedAfterSwapping(UndoSwap.refusal(forAFailedWriteBeside: target.relativePath, failure: stagingFailure))
                    }
                    staged[index] = stagedURL
                }
                var putBack: Bool = true
                refusal = UndoSwap.swapAFile(
                    target, index: index, label: label, staged: &staged, originals: &originals, putBack: &putBack
                )
                if let fileRefusal = refusal, !putBack {
                    // This file's own swap could not be put back: nothing
                    // more is reversed or tidied, recovery settles it.
                    _ = reverse()
                    return .notPutBack(fileRefusal, keptOriginals: originalsLeft())
                }
            case .moveHere(let from, let fromPath, let op):
                // A refusal names a folder the way a teacher finds it now,
                // where it is moved from (U4b); a marker's move keeps its
                // name in the step.
                let namedAs: String = op.knownKind == .move ? fromPath : target.relativePath
                // The pair once more, just before the rename: the content at
                // the place it leaves, nothing where it goes.
                // Without this swap's own files inside, nor the files an
                // earlier swap of the same step left there (a kept original
                // a tidy could not remove, or one an outgoing page rests on):
                // the part-two review's M1.
                var leftOut: [String: UndoItem] = ownFilesInside(from)
                if let seq = UndoSwap.stepSeq(ofLabel: label) {
                    for (inside, item) in UndoSwap.stepsOwnFilesInside(from, seq: seq) {
                        leftOut[inside] = item
                    }
                }
                let fromReading = UndoMoveSide.readNamingFoldersLeftOut(op, at: from, overriding: leftOut)
                let atFrom: UndoMoveSide = fromReading.side
                var atTarget: UndoMoveSide = UndoMoveSide.read(op, at: target.url)
                if op.isCaseOnlyMove, let spelled = UndoMoveSide.spellingListed(from: from, to: target.url) {
                    // One item under two spellings (U4b): it goes in only
                    // while its folder lists the spelling it leaves, and the
                    // rename then replaces nothing (measured: RENAME_EXCL
                    // renames `Media` to `media` on APFS, case-insensitive).
                    switch spelled {
                    case .from:
                        atTarget = .free
                    case .cannotRead:
                        atTarget = .cannotRead
                    case .to, .another:
                        atTarget = .holdsSomethingElse
                    }
                }
                if atFrom == .cannotRead || atTarget == .cannotRead {
                    refusal = .cannotTellNow(path: namedAs)
                } else if atFrom != .holdsTheContent || atTarget != .free {
                    refusal = .changedSince(firstPath: namedAs, others: 0)
                } else {
                    refusal = putInPlace(from.path, at: target.place, namedAs: namedAs)
                    if refusal == nil {
                        followTheMove(from: from, to: target.placeURL)
                        for inside in fromReading.foldersLeftOut {
                            foldersLeftOutOfAMove.append(UndoPlacePath.url(root: target.placeURL, relative: inside))
                        }
                    }
                }
            case .makeTree:
                // Only whether anything is there counts, so every item is read.
                let there: UndoTreeReading = UndoTreeReading.read(at: target.url, rule: .everyItem)
                if there == .cannotRead {
                    refusal = .cannotTellNow(path: target.relativePath)
                } else if there != .absent {
                    refusal = .changedSince(firstPath: target.relativePath, others: 0)
                } else if let stagedURL = staged[index] {
                    if UndoPlacePath.renameExclusively(stagedURL.path, onto: target.place) {
                        staged[index] = nil
                    } else {
                        refusal = UndoSwap.refusal(forAFailedPlacingOf: target.relativePath, failure: errno)
                    }
                } else {
                    refusal = .couldNotWrite(path: target.relativePath)
                }
            case .takeInTree(let stagedFolder, let listingSha, let rule):
                // The pair once more (#899 U4c-1): nothing at the place, then
                // ONE rename that never replaces, then the listing checked
                // where it now is, where nobody else writes into it. A folder
                // whose listing differs goes back to its staged name as it is.
                let atThePlace: UndoTreeReading = UndoTreeReading.read(at: target.url, rule: rule)
                if atThePlace == .cannotRead {
                    refusal = .cannotTellNow(path: target.relativePath)
                } else if atThePlace != .absent {
                    refusal = .changedSince(firstPath: target.relativePath, others: 0)
                } else {
                    refusal = putInPlace(stagedFolder.path, at: target.place, namedAs: target.relativePath)
                    if refusal == nil {
                        // Read once where it now is (row 1's review, LOW 2):
                        // a folder that cannot be read just now cannot be
                        // told changed, so it goes back with cannotTellNow;
                        // one that reads differently goes back as changed.
                        let placed: UndoTreeReading = UndoTreeReading.read(at: target.url, rule: rule)
                        if placed.listingSha != listingSha {
                            if !UndoSwap.renameExclusively(target.placeURL, onto: stagedFolder) || placed == .cannotRead {
                                refusal = .cannotTellNow(path: target.relativePath)
                            } else {
                                refusal = .changedSince(firstPath: target.relativePath, others: 0)
                            }
                        }
                    }
                }
            case .takeTree(let listingSha, let rule, let made):
                // Renamed aside FIRST, then its listing checked where nobody
                // else writes into it: a file added while the folder was
                // being walked can no longer go aside unseen and be deleted
                // with it (the hard review of U2b, MEDIUM 4). A folder that
                // differs is put back as it is and the take-out refused.
                // The next free name, as for a file's kept original: one
                // that is taken is never this swap's own, so it is never
                // reused or refused for good (the first review of U3c,
                // LOW 3).
                guard let asideURL = UndoSwap.freeKeptName(for: target.placeURL, label: label) else {
                    return refusedAfterSwapping(.couldNotWrite(path: target.relativePath))
                }
                if !UndoSwap.renameExclusively(target.placeURL, onto: asideURL) {
                    let failure: Int32 = errno
                    if !UndoCheck.isStillToTakeOut(at: target.url, listingSha: listingSha, rule: rule, made: made) {
                        refusal = .changedSince(firstPath: target.relativePath, others: 0)
                    } else {
                        refusal = UndoSwap.refusal(forAFailedChangeOf: target.relativePath, failure: failure)
                    }
                } else if !UndoCheck.isStillToTakeOut(at: asideURL, listingSha: listingSha, rule: rule, made: made) {
                    // Put back as it is: a change since. If its place was taken
                    // in that instant it stays aside, hidden and whole, never
                    // deleted, and the refusal is cannotTellNow, which never
                    // clears the list (the second hard review, MEDIUM 3).
                    if UndoSwap.renameExclusively(asideURL, onto: target.placeURL) {
                        refusal = .changedSince(firstPath: target.relativePath, others: 0)
                    } else {
                        refusal = .cannotTellNow(path: target.relativePath)
                    }
                } else {
                    originals[index] = asideURL
                }
            case .setExternal(let externalTarget, let expected, let value):
                var found: UndoExternalReading = UndoExternalReading.cannotTell
                let isAWebsite: Bool = UndoDeployStep.isWebsiteTarget(externalTarget)
                if isAWebsite {
                    // Read again just before it is set (#1071 D4a): from
                    // what the move read before the list's lock was taken,
                    // or after a roll-back of this move (MEDIUM 2 of its
                    // review); the host only when nothing was read ahead.
                    found = places.readWebsite(externalTarget, expecting: expected)
                } else {
                    found = places.read(externalTarget)
                }
                if isAWebsite && found == .cannotTell {
                    refusal = .cannotTellNow(path: target.relativePath)
                } else if !UndoCheck.externalMatches(found, expected) {
                    refusal = .changedSince(firstPath: target.relativePath, others: 0)
                } else {
                    switch places.writeSaying(externalTarget, value) {
                    case .written:
                        break
                    case .notWritten:
                        refusal = .couldNotWrite(path: target.relativePath)
                    case .changedSince:
                        refusal = .changedSince(firstPath: target.relativePath, others: 0)
                    case .startsAtTheNextLogin:
                        // Set back, and launchd would not load it now: it
                        // starts at the next login. Named on its own, never
                        // as left apart (the re-review of U3b's fixes, LOW 2).
                        startsAtTheNextLogin?(target.relativePath)
                    }
                }
                if refusal != nil, let leaveApart, externalTarget.hasPrefix(UndoOp.scheduledDeployFamily + ":") {
                    // Left as it is and named, the rest goes on: an Undo or
                    // a Redo only (see `leaveApart`).
                    leaveApart(target.relativePath)
                    leftApartAt.insert(index)
                    refusal = nil
                }
            case .folderDeploy(let op, let folderRoot, let direction, let mover):
                // Judged once more, just before its files move.
                switch UndoFolderDeploy.verdict(op, direction: direction, root: folderRoot) {
                case .canMove, .alreadyThere:
                    var failedAt: String? = nil
                    switch UndoFolderDeploy.moveSaying(op, direction: direction, root: folderRoot, mover: mover) {
                    case .moved:
                        break
                    case .refused(let path):
                        failedAt = path
                    case .leftPartWay(let path):
                        failedAt = path
                        aFolderLeftPartWay = true
                    }
                    if let failed = failedAt {
                        // The teacher knows the deploy's folder, not the
                        // file inside it that failed (Round 33 number 1:
                        // "Undo Deploy to a folder with a file that could
                        // not be written uses the first"): the folder is
                        // named, the file goes on the trail's line.
                        var place: String = failed
                        if let destination = op.destination, !destination.isEmpty {
                            place = destination
                            if !failed.isEmpty && failed != destination {
                                UndoFolderDeploy.noteTheFileThatCouldNotBeWritten(failed)
                            }
                        }
                        refusal = .couldNotWrite(path: place)
                    }
                case .changedSince(let path):
                    refusal = .changedSince(firstPath: path, others: 0)
                case .cannotTell:
                    refusal = .cannotTellNow(path: target.relativePath)
                }
            case .trashRename(let from, let op, let makesItsFolder):
                // The pair once more, just before the rename (#899 U5a): that
                // very file where it leaves, nothing where it goes.
                guard let identity = op.identity else {
                    refusal = .notReadable
                    break
                }
                // Going back into the folder the file leaves the Trash, so
                // the pair must stand as the step left it; going forward, as
                // it was before.
                let pair: UndoOpState = makesItsFolder
                    ? UndoCheck.trashPairState(atThePath: target.place, inTheTrash: from, identity: identity)
                    : UndoCheck.trashPairState(atThePath: from, inTheTrash: target.place, identity: identity)
                let wanted: UndoOpState = makesItsFolder ? .after : .before
                if pair == .cannotTell {
                    refusal = .cannotTellNow(path: target.relativePath)
                } else if pair != wanted {
                    refusal = .changedSince(firstPath: target.relativePath, others: 0)
                } else {
                    if makesItsFolder {
                        refusal = putInPlace(from, at: target.place, namedAs: target.relativePath)
                    } else if !UndoPlacePath.renameExclusively(from, onto: target.place) {
                        refusal = UndoSwap.refusal(forAFailedPlacingOf: target.relativePath, failure: errno)
                    }
                }
            }
            if let refusal {
                if unlocksPlantoirsOwn, unlocked[index] == nil, let root,
                   let locked = UndoLockedFile.plantoirsOwn(stopping: target, refusal, root: root),
                   UndoLockedFile.unlock(locked) {
                    // The same change once more, its file unlocked.
                    unlocked[index] = locked
                    continue
                }
                return refusedAfterSwapping(refusal)
            }
            swapsMade += 1
            index += 1
        }

        if UndoKillPoints.stopsHere(.afterTheLastSwap) {
            return .stoppedByATest
        }
        // 3. Every swap went in: the kept originals are no longer needed.
        if tidy() {
            return .stoppedByATest
        }
        // A folder the step made for a carried edit goes with the edit, if it
        // is empty now; `rmdir` never removes one holding anything.
        for folder in foldersLeftOutOfAMove {
            UndoSwap.removeAFolderLeftOut(folder)
        }
        for target in targets {
            if case .setExternal = target.change {
                continue
            }
            UndoFiles.syncFolder(target.url.deletingLastPathComponent())
        }
        return .swapped
    }

    /// U4b2-10: a folder a moved folder's last look left out, removed
    /// where it now is when it holds nothing but, perhaps, the Finder's
    /// record of a window (`UndoTreeListing.ignoredName`, never listed,
    /// which goes with its folder as a folder taken out takes it: review 1
    /// of U4b2-10, MEDIUM 2). That record goes first only when it is a
    /// regular file and the folder holds nothing else; a link of that name,
    /// or anything else inside, leaves the folder and everything in it.
    static func removeAFolderLeftOut(_ folder: URL) {
        guard let names = try? FileManager.default.contentsOfDirectory(atPath: folder.path) else {
            return
        }
        if names == [UndoTreeListing.ignoredName] {
            let record: URL = folder.appendingPathComponent(UndoTreeListing.ignoredName)
            var information: stat = stat()
            let found: Int32 = record.withUnsafeFileSystemRepresentation { path in
                guard let path else {
                    return -1
                }
                return lstat(path, &information)
            }
            if found != 0 || information.st_mode & S_IFMT != S_IFREG {
                return
            }
            try? FileManager.default.removeItem(at: record)
        }
        // Not told when it fails: every swap has gone in, and a folder that
        // will not go holds something (a file put there since the last
        // look), so it is left with what it holds, as `removeTheFoldersMade`
        // leaves one. Never a refusal after the step is done.
        _ = folder.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return Int32(-1)
            }
            return rmdir(path)
        }
    }

    /// The place to name when a change no longer stays inside the working
    /// folder, links resolved (nil: it does): for a move, the first of its
    /// op's places, in the order path, from, to, that leads out, by the
    /// same rule the planning check uses (`UndoCheck.placeLeavingTheFolder`;
    /// U4b2-2 review 1, MEDIUM 1), never the other side of the move; for
    /// any other change, the place it changes.
    static func placeLeadingOut(_ target: UndoSwapTarget, root: URL) -> String? {
        if staysInside(target, root: root) {
            return nil
        }
        if case .moveHere(_, _, let op) = target.change,
           let leadingOut = UndoCheck.placeLeavingTheFolder(op, root: root) {
            return leadingOut
        }
        return target.relativePath
    }

    /// Whether every place a change touches is still inside the working
    /// folder, links resolved.
    static func staysInside(_ target: UndoSwapTarget, root: URL) -> Bool {
        switch target.change {
        case .setExternal, .folderDeploy:
            return true
        case .moveHere(_, let fromPath, let op):
            return UndoPlaces.staysInside(root, fromPath, namedBy: op)
                && UndoPlaces.staysInside(root, target.relativePath, namedBy: op)
        case .trashRename(_, let op, _):
            // Only its path is in the working folder; the Trash place never is.
            return UndoPlaces.staysInside(root, target.relativePath, namedBy: op)
        default:
            return UndoPlaces.staysInside(root, target.relativePath)
        }
    }

    /// One file's swap: re-read, keep the original, rename the new content
    /// in (or remove the file). The refusal, or nil when it went in.
    ///
    /// After the rename the kept original is read back (the Windows W2b
    /// review's finding, matched here; documentation 12, W2b). Another
    /// program that edited the file IN PLACE between the re-read and the
    /// rename wrote into the inode the original is a hard link to, so its
    /// edit is there and nowhere else: the tidy would have deleted it. When
    /// the original no longer holds what the check saw, it is put back over
    /// the new content and the swap is refused `changedSince` (the edit is
    /// the teacher's, kept whole); when it cannot be read back, it is put
    /// back too and the swap is refused `cannotTellNow`. `putBack` is false
    /// when that put-back itself failed. A volume without hard links keeps a
    /// COPY (`keep`), which an edit after the copy never reaches: there the
    /// race is not seen, as before.
    private static func swapAFile(
        _ target: UndoSwapTarget,
        index: Int,
        label: String,
        staged: inout [URL?],
        originals: inout [URL?],
        putBack: inout Bool
    ) -> UndoRefusal? {
        let now: UndoItem = UndoItem.read(at: target.url)
        if now == .unreadable {
            return .cannotTellNow(path: target.relativePath)
        }
        if now.data != target.expected || (target.expected == nil && now != .absent) {
            return .changedSince(firstPath: target.relativePath, others: 0)
        }
        if now != .absent {
            // A name nothing holds. One that is taken is not this swap's own
            // (it has kept nothing yet), so it is never removed: it may be
            // the only copy of what the page once held, kept by an earlier
            // undo of this same step whose edit raced it, by another Mac
            // syncing this folder, or by a list since started again, whose
            // step numbers can be the same as this one's (the third review
            // of U3a, LOW 6). The next free name, `-2-orig`, `-3-orig` and
            // on, still reads as this label's kept original.
            // Kept only under a name this swap makes itself, never over a
            // file that appeared there after the name was found free: then
            // the next free name is taken (the first review of U3c, LOW 4).
            var originalURL: URL = UndoSwap.besideURL(for: target.placeURL, label: label, role: "orig")
            var keptFailure: Int32? = nil
            var tries: Int = 0
            while true {
                tries += 1
                guard tries <= 1000, let freeURL = UndoSwap.freeKeptName(for: target.placeURL, label: label) else {
                    return .couldNotWrite(path: target.relativePath)
                }
                originalURL = freeURL
                UndoKillPoints.beforeKeepingTheOriginal?(index, originalURL)
                keptFailure = UndoKillPoints.keepingTheOriginalFails?(index)
                if keptFailure == nil {
                    keptFailure = UndoSwap.keep(target.url, as: originalURL)
                }
                if keptFailure != EEXIST {
                    break
                }
            }
            if let keptFailure {
                // Only what this swap made: `keep` never makes a file over
                // one that is there, so this is a part-made copy of its own.
                _ = UndoSwap.removeStaged(originalURL)
                // On a volume without hard links the original is COPIED,
                // and a copy can fail for room or permission: the same word
                // as a staging write that fails (the review of U2a, LOW 1).
                if UndoSwap.isRoomOrPermission(keptFailure) {
                    return UndoSwap.refusal(forAFailedChangeOf: target.relativePath, failure: keptFailure)
                }
                return .fileIsInUse(path: target.relativePath)
            }
            originals[index] = originalURL
        }
        UndoKillPoints.beforeTheRename?(index, target.url)
        var wentIn: Bool = true
        var failure: Int32 = 0
        if let stagedURL = staged[index] {
            if now == .absent {
                // A new page never replaces one that appeared since it was
                // looked for (#1049).
                wentIn = UndoPlacePath.renameExclusively(stagedURL.path, onto: target.place)
                failure = wentIn ? 0 : errno
                if failure == EEXIST {
                    return .changedSince(firstPath: target.relativePath, others: 0)
                }
            } else {
                wentIn = UndoPlacePath.rename(stagedURL.path, onto: target.place)
                failure = wentIn ? 0 : errno
            }
            if wentIn {
                staged[index] = nil
            }
        } else {
            // A delete reads its error number too, so a file locked in the
            // Finder is not called in use (the review of Mac E, LOW 1).
            failure = UndoSwap.removeAndTellWhyNot(target.url)
            wentIn = failure == 0
        }
        if !wentIn {
            if let originalURL = originals[index] {
                // A locked page's original is a copy that is locked too.
                _ = UndoSwap.removeStaged(originalURL)
                originals[index] = nil
            }
            return UndoSwap.refusal(forAFailedChangeOf: target.relativePath, failure: failure)
        }
        guard let originalURL = originals[index] else {
            return nil
        }
        let keptNow: UndoItem = UndoItem.read(at: originalURL)
        if keptNow.data == target.expected && keptNow.data != nil {
            return nil
        }
        let refusal: UndoRefusal = keptNow == .unreadable
            ? .cannotTellNow(path: target.relativePath)
            : .changedSince(firstPath: target.relativePath, others: 0)
        if UndoKillPoints.putBackFailsAt?(index) != true && UndoSwap.putBackAKeptOriginal(originalURL, onto: target) {
            originals[index] = nil
        } else {
            putBack = false
        }
        return refusal
    }

    /// A kept original put back at its page: over the new content only while
    /// the page still holds what the swap wrote there, and exclusively when
    /// nothing is there, so a change another program made since is not
    /// replaced (#1049). The page is read just before the rename: a write in
    /// the instant between the two is not seen. False leaves both files for
    /// recovery.
    static func putBackAKeptOriginal(_ originalURL: URL, onto target: UndoSwapTarget) -> Bool {
        guard let replacement = target.replacement else {
            return UndoSwap.renameExclusively(originalURL, onto: target.placeURL)
        }
        switch UndoItem.read(at: target.url) {
        case .absent:
            return UndoSwap.renameExclusively(originalURL, onto: target.placeURL)
        case .file(let now):
            if now != replacement {
                return false
            }
            return UndoSwap.rename(originalURL, onto: target.placeURL)
        case .notAFile, .unreadable:
            return false
        }
    }

    /// The new file a swap made, taken away again: only while it still holds
    /// what the swap wrote (#1049), read just before it is removed: a write
    /// in the instant between the two is not seen. True when nothing is
    /// there. False leaves what is there for recovery.
    static func takeAwayTheFileMade(_ target: UndoSwapTarget) -> Bool {
        switch UndoItem.read(at: target.url) {
        case .absent:
            return true
        case .file(let now):
            if now != target.replacement {
                return false
            }
            return (try? FileManager.default.removeItem(at: target.url)) != nil
        case .notAFile, .unreadable:
            return false
        }
    }

    /// A rename that never replaces what is at the destination
    /// (`UndoPlacePath.renameRefusingWhatIsThere`): false when anything is
    /// there, or it failed, with `errno` saying which.
    static func renameExclusively(_ from: URL, onto to: URL) -> Bool {
        let failure: Int32 = from.withUnsafeFileSystemRepresentation { fromPath in
            return to.withUnsafeFileSystemRepresentation { toPath in
                guard let fromPath, let toPath else {
                    return -1
                }
                return UndoPlacePath.renameRefusingWhatIsThere(fromPath, toPath)
            }
        }
        errno = failure
        return failure == 0
    }

    /// `.<name>.plantoir-undo-<label>-<role>` in the target's own folder:
    /// a dot file, so Obsidian and the website builder pass over it.
    static func besideURL(for target: URL, label: String, role: String) -> URL {
        // From the target's own String (#899 U4d-0b): the name a recovery
        // reads its place from (`placeOfStagedName`) keeps the place's bytes.
        let name: String = "." + UndoPlacePath.lastPart(of: target.path) + stagedMarker + label + "-" + role
        return UndoPlacePath.url(beside: target.path, named: name)
    }

    /// The place a staged name stands beside: the name between its leading
    /// dot and its LAST `.plantoir-undo-`, or nil.
    static func placeOfStagedName(_ name: String) -> String? {
        guard name.hasPrefix("."), let marker = name.range(of: stagedMarker, options: .backwards) else {
            return nil
        }
        let place: String = String(name[name.index(after: name.startIndex)..<marker.lowerBound])
        return place.isEmpty ? nil : place
    }

    /// The staged name a folder taken out is renamed to before it is
    /// deleted: its `-orig` role becomes `-gone`, which `isAFolderSetAside`
    /// never matches, so recovery finishes the delete of whatever is left
    /// under it as it does any staged file.
    static func goneURL(for asideURL: URL) -> URL {
        let name: String = UndoPlacePath.lastPart(of: asideURL.path)
        let stem: String = name.hasSuffix("-orig") ? String(name.dropLast("-orig".count)) : name
        return UndoPlacePath.url(beside: asideURL.path, named: stem + "-gone")
    }

    /// Deletes a folder a swap took out, once every change has gone in: one
    /// rename to its `-gone` name (atomic: the folder is wholly the teacher's
    /// set-aside folder or wholly a leftover to finish deleting), then the
    /// recursive delete, which is not atomic. If the rename fails the folder
    /// is left whole under its `-orig` name, never deleted in place. True
    /// only when a test stopped it between the rename and the end of the
    /// delete (`UndoKillPoint.whileDeletingAFolder`).
    static func removeAFolderTakenOut(_ asideURL: URL) -> Bool {
        let goneURL: URL = UndoSwap.goneURL(for: asideURL)
        if FileManager.default.fileExists(atPath: goneURL.path) {
            // An earlier delete under this label cut short: finished first,
            // its files' locks lifted inside the `-gone` folder.
            ReferenceLock.clearLock(at: goneURL)
            try? FileManager.default.removeItem(at: goneURL)
        }
        if !UndoSwap.renameExclusively(asideURL, onto: goneURL) {
            return false
        }
        if UndoKillPoints.stopsHere(.whileDeletingAFolder) {
            return true
        }
        // A reference course's files carry the user-immutable flag, which
        // no delete gets past (U4c-4). Lifted only here, inside the folder
        // already under its `-gone` name once every change has gone in, so
        // a step refused or set back never loses a flag. A flag that will
        // not lift stops the delete, and the `-gone` folder is finished by
        // a later tidy.
        ReferenceLock.clearLock(at: goneURL)
        _ = UndoSwap.removeStaged(goneURL)
        return false
    }

    /// The first name nothing holds for this label's kept original beside
    /// a place: `-orig`, then `-2-orig`, `-3-orig` and on, for a file's
    /// original and a folder set aside alike. Nil after a thousand.
    static func freeKeptName(for place: URL, label: String) -> URL? {
        var keptURL: URL = UndoSwap.besideURL(for: place, label: label, role: "orig")
        var number: Int = 2
        while UndoSwap.somethingIsAt(keptURL) {
            if number > 1000 {
                return nil
            }
            keptURL = UndoSwap.besideURL(for: place, label: label, role: "\(number)-orig")
            number += 1
        }
        return keptURL
    }

    /// Whether anything (a file, a folder, a link, even a broken one) holds
    /// this name.
    static func somethingIsAt(_ url: URL) -> Bool {
        var information: stat = stat()
        let found: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return lstat(path, &information)
        }
        return found == 0
    }

    /// Whether a staged item is a folder kept aside as an original (`-orig`):
    /// a folder a tree op took out, which holds the teacher's files.
    static func isAFolderSetAside(_ url: URL) -> Bool {
        if !url.lastPathComponent.hasSuffix("-orig") {
            return false
        }
        var information: stat = stat()
        let found: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            return lstat(path, &information)
        }
        return found == 0 && (information.st_mode & S_IFMT) == S_IFDIR
    }

    /// The step a swap's label belongs to (every step's label is
    /// "<seq>-<work>"), or nil for a label that names no step.
    static func stepSeq(ofLabel label: String) -> Int? {
        guard let dash = label.firstIndex(of: "-") else {
            return nil
        }
        return Int(label[label.startIndex..<dash])
    }

    /// Every staged file and kept original of step `seq`, from any of its
    /// swaps (its apply, an undo, a redo, a recovery), inside `folder`,
    /// relative to it, as absent: a move's pair is judged without them
    /// (U4b, the part-two review's M1). Only the step's own names, by
    /// marker; anything else inside the folder still counts.
    static func stepsOwnFilesInside(_ folder: URL, seq: Int) -> [String: UndoItem] {
        var found: [String: UndoItem] = [:]
        let ownMarker: String = stagedMarker + "\(seq)-"
        // Never through a link (review 1 of U4b2-14): a place that is a
        // link now holds nothing of the step's, and listing it would read
        // what it leads to.
        if UndoTreeReading.linkTarget(at: folder) != nil {
            return found
        }
        guard let walker = FileManager.default.enumerator(atPath: folder.path) else {
            return found
        }
        while let inside = walker.nextObject() as? String {
            let name: String = (inside as NSString).lastPathComponent
            if name.hasPrefix(".") && name.contains(ownMarker) {
                found[inside] = .absent
            }
        }
        return found
    }

    /// Whether a file name is one a swap for this label left.
    static func isStaged(_ name: String, label: String) -> Bool {
        return name.hasPrefix(".") && name.contains(stagedMarker + label + "-")
    }

    static func rename(_ from: URL, onto to: URL) -> Bool {
        let result: Int32 = from.withUnsafeFileSystemRepresentation { fromPath in
            return to.withUnsafeFileSystemRepresentation { toPath in
                guard let fromPath, let toPath else {
                    return -1
                }
                return Darwin.rename(fromPath, toPath)
            }
        }
        return result == 0
    }

    /// Whether an error number says the disk is full or the folder will not
    /// take a new file, rather than that a file is held.
    static func isRoomOrPermission(_ failure: Int32) -> Bool {
        return failure == ENOSPC || failure == EDQUOT || failure == EROFS || failure == EACCES || failure == EPERM
    }

    /// The refusal for a NEW file written beside `path` (a staging write)
    /// that the system turned down with `failure`: locked, read-only or a
    /// full disk when it said so; otherwise a write whose cause was not
    /// told, never `fileIsInUse`, since no other program can hold a file
    /// that did not exist (the re-review of Mac E, MEDIUM 1).
    static func refusal(forAFailedWriteBeside path: String, failure: Int32) -> UndoRefusal {
        if isRoomOrPermission(failure) {
            return refusal(forAFailedChangeOf: path, failure: failure)
        }
        return .couldNotWrite(path: path)
    }

    /// The error number a staging write was turned down with, whether at the
    /// write or as it was pushed to the disk; 0 when none was given.
    static func stagingErrorNumber(of error: Error) -> Int32 {
        guard let journalError = error as? UndoJournalError else {
            return 0
        }
        switch journalError {
        case .couldNotStoreContent(let failure), .couldNotSync(let failure):
            return failure
        default:
            return 0
        }
    }

    /// Removes `url`; 0 when it went, otherwise the error number the system
    /// gave (-1 when it gave none), for `refusal(forAFailedChangeOf:failure:)`.
    static func removeAndTellWhyNot(_ url: URL) -> Int32 {
        do {
            try FileManager.default.removeItem(at: url)
            return 0
        } catch {
            let number: Int32 = errorNumber(of: error)
            if number == 0 {
                return -1
            }
            return number
        }
    }

    /// The POSIX error number inside a thrown error: its own when it is a
    /// POSIX error, otherwise the POSIX error underneath; 0 when there is none.
    static func errorNumber(of error: Error) -> Int32 {
        let thrown: NSError = error as NSError
        if thrown.domain == NSPOSIXErrorDomain {
            return Int32(thrown.code)
        }
        if let underneath = thrown.userInfo[NSUnderlyingErrorKey] as? NSError, underneath.domain == NSPOSIXErrorDomain {
            return Int32(underneath.code)
        }
        return 0
    }

    /// The refusal for a change of `path` that the system turned down with
    /// `failure` (Round 38 number 1, #899 Mac E): a locked or read-only
    /// file, no permission or a full disk is `couldNotWrite`, never said to
    /// be in use by another program; any other failure is `fileIsInUse`.
    static func refusal(forAFailedChangeOf path: String, failure: Int32) -> UndoRefusal {
        if isRoomOrPermission(failure) {
            var problem: UndoWriteProblem = .notTold
            if failure == EPERM {
                problem = .locked
            } else if failure == EACCES || failure == EROFS {
                problem = .readOnly
            }
            return .couldNotWrite(path: path, diskIsFull: failure == ENOSPC || failure == EDQUOT, problem: problem)
        }
        // A drive that cannot do what was asked: no program holds anything
        // (#1124).
        if UndoPlacePath.hasNoExclusiveRename(failure) {
            return .couldNotWrite(path: path)
        }
        return .fileIsInUse(path: path)
    }

    /// The refusal when something could not be put at `path` by the rename
    /// that never replaces. `EEXIST` there is another program's file or
    /// folder, put at the place after the last look: a change since (Round
    /// 43 number 54), never in use. Not for a rename onto one of Plantoir's
    /// own hidden names, where a taken name says nothing about the teacher's.
    static func refusal(forAFailedPlacingOf path: String, failure: Int32) -> UndoRefusal {
        if failure == EEXIST {
            return .changedSince(firstPath: path, others: 0)
        }
        return refusal(forAFailedChangeOf: path, failure: failure)
    }

    /// Keeps the original under a second name: a hard link where the volume
    /// has them, a copy (data, mode, extended attributes) where it does not.
    /// Nil when it was kept, otherwise the error number of the last try.
    static func keep(_ url: URL, as keptURL: URL) -> Int32? {
        let linked: Int32 = url.withUnsafeFileSystemRepresentation { fromPath in
            return keptURL.withUnsafeFileSystemRepresentation { toPath in
                guard let fromPath, let toPath else {
                    return -1
                }
                return link(fromPath, toPath) == 0 ? 0 : errno
            }
        }
        if linked == 0 {
            return nil
        }
        if linked == EEXIST {
            // Something appeared at the name: never copied over, never this
            // swap's to remove.
            return EEXIST
        }
        return UndoSwap.keepByCopying(url, as: keptURL)
    }

    /// The copy a volume without hard links keeps an original as: data,
    /// mode and extended attributes, and EXCLUSIVE, so a file that appears
    /// at the name in this instant is never overwritten (the first review of
    /// U3c, LOW 4; `EEXIST` then). Nil when it was kept.
    static func keepByCopying(_ url: URL, as keptURL: URL) -> Int32? {
        let flags: copyfile_flags_t = copyfile_flags_t(COPYFILE_DATA | COPYFILE_SECURITY | COPYFILE_XATTR | COPYFILE_EXCL)
        let copied: Int32 = url.withUnsafeFileSystemRepresentation { fromPath in
            return keptURL.withUnsafeFileSystemRepresentation { toPath in
                guard let fromPath, let toPath else {
                    return -1
                }
                let result: Int32 = copyfile(fromPath, toPath, nil, flags)
                return result == 0 ? 0 : errno
            }
        }
        if copied == 0 {
            return nil
        }
        return copied
    }

    /// Whether a kept original's bytes hash to one of these.
    static func holdsAnyOf(_ shas: Set<String>, _ keptURL: URL) -> Bool {
        if shas.isEmpty {
            return false
        }
        guard case .file(let kept) = UndoItem.read(at: keptURL) else {
            return false
        }
        return shas.contains(UndoHash.sha256(of: kept))
    }

    /// Whether a kept original is NOT the only copy of what it holds: its
    /// place holds a file with the same bytes (the original was kept and the
    /// new content never went in, or recovery put it back). A kept original
    /// that differs from its place, or whose place is gone, is the only copy
    /// of what the page held before, and of an edit that raced the swap
    /// (the second review of U3a, MEDIUM b).
    static func isACopyOfItsPlace(_ keptURL: URL, place: URL) -> Bool {
        guard case .file(let kept) = UndoItem.read(at: keptURL) else {
            return false
        }
        guard case .file(let there) = UndoItem.read(at: place) else {
            return false
        }
        return kept == there
    }

    /// Removes one of the swap's OWN staged files. A kept original copied
    /// from a file marked immutable carries the mark (copyfile keeps it:
    /// measured in U1's third round, the copy was `uchg` and could not be
    /// removed), so a removal that is refused clears the file's flags and
    /// tries once more. Only ever a staged file, and only one with a single
    /// link: a kept original that is a hard link shares its flags with the
    /// teacher's page (a reference course's lock, plan 2.6), and those are
    /// never touched.
    static func removeStaged(_ url: URL) -> Bool {
        if (try? FileManager.default.removeItem(at: url)) != nil {
            return true
        }
        var information: stat = stat()
        let cleared: Int32 = url.withUnsafeFileSystemRepresentation { path in
            guard let path else {
                return -1
            }
            if lstat(path, &information) != 0 || information.st_nlink != 1 || (information.st_mode & S_IFMT) != S_IFREG {
                return -1
            }
            return chflags(path, 0)
        }
        if cleared != 0 {
            return false
        }
        return (try? FileManager.default.removeItem(at: url)) != nil
    }

    /// The visible name a folder set aside, or a page kept only in its
    /// hidden original, is kept under when something else holds its place:
    /// `<name> (kept by Undo)`, then `(kept by Undo) 2`, `(kept by Undo) 3`
    /// and on, as the Finder names a second copy (Round 43 number 58), the first that nothing holds. A page's words go before its
    /// extension (`Unit 1, Day 3 (kept by Undo).md`, Russell's ruling of
    /// 2026-11-26); a folder's after its whole name.
    static func visibleName(for place: String, number: Int, isAPage: Bool = false) -> String {
        var words: String = " (kept by Undo)"
        if number > 1 {
            words = " (kept by Undo) \(number)"
        }
        let pageExtension: String = (place as NSString).pathExtension
        if isAPage && !pageExtension.isEmpty {
            let stem: String = (place as NSString).deletingPathExtension
            return stem + words + "." + pageExtension
        }
        return place + words
    }

    /// Renames a folder set aside to the first visible name beside its
    /// place that nothing holds, never over anything. True when it went.
    static func keepUnderAVisibleName(
        _ stagedURL: URL,
        place: URL,
        hiddenName: String,
        matched: Bool,
        onAside: ((UndoAsideFolder) -> Void)?
    ) -> Bool {
        return UndoSwap.renameToAVisibleName(stagedURL, place: place, isAPage: false, tellingFirst: { keptURL in
            onAside?(UndoAsideFolder(place: place, hiddenName: hiddenName, foundAt: stagedURL, keptAs: keptURL, matched: matched))
        })
    }

    /// The one naming loop for a folder and a page: renames the hidden item
    /// to the first visible name beside its place that nothing holds, in a
    /// rename that never replaces; a name taken is skipped. `tellingFirst`
    /// is told the name just BEFORE the rename (the intent first). True
    /// when it went.
    static func renameToAVisibleName(
        _ stagedURL: URL,
        place: URL,
        isAPage: Bool,
        tellingFirst: (URL) -> Void
    ) -> Bool {
        var number: Int = 1
        while number <= 1000 {
            // From the place's own String (#899 U4d-0b): the part of the
            // visible name that came from the place keeps its bytes.
            let keptURL: URL = UndoPlacePath.url(
                beside: place.path,
                named: UndoSwap.visibleName(for: UndoPlacePath.lastPart(of: place.path), number: number, isAPage: isAPage)
            )
            number += 1
            if UndoTreeReading.read(at: keptURL, rule: .everyItem) != .absent {
                continue
            }
            tellingFirst(keptURL)
            if UndoSwap.renameExclusively(stagedURL, onto: keptURL) {
                return true
            }
            if UndoTreeReading.read(at: keptURL, rule: .everyItem) == .absent {
                // Not taken in that instant: the rename itself failed.
                return false
            }
        }
        return false
    }

    /// Removes what a swap for this label left beside these files. True
    /// when nothing of it is left (a file another program holds, or one
    /// made immutable, stays until a later try).
    ///
    /// A FOLDER set aside (`-orig`, a tree taken out) is the teacher's own
    /// and is never deleted here. Whenever its place is free it is renamed
    /// back into it, whatever its listing; whether its listing is the one
    /// `asideListings` records for that place decides what recovery makes
    /// of the step, not where the folder goes (the director's rule after
    /// U2b's third review). When something else holds its place it is
    /// renamed to a visible name beside it, `<name> (kept by Undo)`, or
    /// `(kept by Undo) 2` and on when that is taken too, so nothing of the
    /// teacher's stays hidden and nothing is merged or overwritten
    /// (Russell's ruling of 2026-11-19). Both renames never replace, so
    /// either happened or did not, and a death after one leaves nothing to
    /// redo. `onAside` is told BEFORE the rename (the intent first: a death
    /// between the rename and the trail line would lose it, the fourth
    /// review's LOW 4). When its place cannot be read now, it is left as it
    /// is for a later try and nothing is said (LOW 3). Its place is read
    /// from the name itself, up to the LAST marker, so a recovery's own
    /// `-recover-orig` is read as the same place. A `-gone` folder is a
    /// delete cut short (`removeAFolderTakenOut`) and is finished here.
    @discardableResult
    static func tidyLeftovers(
        label: String,
        beside urls: [URL],
        asideListings: [String: UndoAsideListing] = [:],
        onAside: ((UndoAsideFolder) -> Void)? = nil,
        root: URL? = nil,
        keepingOnlyCopies: Bool = false,
        unlessTheListHolds listHolds: ((_ kept: URL, _ place: URL) -> Bool)? = nil,
        keepingCopiesHolding notInTheList: Set<String> = []
    ) -> Bool {
        var allGone: Bool = true
        var folders: [URL] = []
        for url in urls {
            let folder: URL = url.deletingLastPathComponent()
            if !folders.contains(folder) {
                folders.append(folder)
            }
        }
        for folder in folders {
            // Never tidied through a link that leaves the working folder (the
            // third hard review of U2b, LOW 3).
            if let root, let rootReal = UndoPlaces.resolved(root.path),
               let folderReal = UndoPlaces.resolved(folder.path),
               folderReal != rootReal && !folderReal.hasPrefix(rootReal + "/") {
                continue
            }
            let names: [String]
            do {
                names = try FileManager.default.contentsOfDirectory(atPath: folder.path)
            } catch CocoaError.fileReadNoSuchFile {
                // The folder is gone, and whatever was staged in it.
                continue
            } catch {
                // Not known to be tidied: a later try looks again.
                allGone = false
                continue
            }
            for name in names where UndoSwap.isStaged(name, label: label) {
                let stagedURL: URL = UndoPlacePath.url(root: folder, relative: name)
                if UndoSwap.isAFolderSetAside(stagedURL) {
                    // A teacher's folder a dead process renamed aside.
                    guard let original = UndoSwap.placeOfStagedName(name) else {
                        allGone = false
                        continue
                    }
                    let originalURL: URL = UndoPlacePath.url(root: folder, relative: original)
                    let recorded: UndoAsideListing? = asideListings[originalURL.standardizedFileURL.path]
                    var matched: Bool = false
                    if let recorded {
                        matched = UndoTreeReading.read(at: stagedURL, rule: recorded.rule).listingSha == recorded.sha
                    }
                    let inItsPlace: UndoTreeReading = UndoTreeReading.read(at: originalURL, rule: .everyItem)
                    if inItsPlace == .cannotRead {
                        // Not known to be free or taken: a later try looks again.
                        allGone = false
                        continue
                    }
                    if inItsPlace == .absent {
                        onAside?(UndoAsideFolder(place: originalURL, hiddenName: name, foundAt: stagedURL, keptAs: nil, matched: matched))
                        if !UndoSwap.renameExclusively(stagedURL, onto: originalURL) {
                            allGone = false
                        }
                        continue
                    }
                    if !UndoSwap.keepUnderAVisibleName(stagedURL, place: originalURL, hiddenName: name, matched: matched, onAside: onAside) {
                        allGone = false
                    }
                    continue
                }
                // A step that did not settle keeps a kept original that is
                // the only copy of what its page held (the second review of
                // U3a, MEDIUM b, and the Windows recovery review's 15): never
                // tidied away, left beside its page under its staged name.
                // With `listHolds`, a kept original whose bytes are exactly
                // what the list gives for its page (by the recorded hash, or
                // derived from what the page holds now) is not the only copy,
                // so it is tidied; one that holds anything else (an edit that
                // raced the swap, a hand edit) is kept (the third review of
                // U3a, LOW 1).
                if keepingOnlyCopies && name.hasSuffix("-orig"), let place = UndoSwap.placeOfStagedName(name) {
                    let placeURL: URL = UndoPlacePath.url(root: folder, relative: place)
                    let theListHoldsIt: Bool = listHolds?(stagedURL, placeURL) ?? false
                    if !UndoSwap.isACopyOfItsPlace(stagedURL, place: placeURL) && !theListHoldsIt {
                        continue
                    }
                    // A copy of its page whose bytes the list would not take
                    // just now: the step's next move the other way would
                    // leave them in no file, so it stays (the second review
                    // of U3c, MEDIUM).
                    if UndoSwap.holdsAnyOf(notInTheList, stagedURL) {
                        continue
                    }
                }
                if name.hasSuffix("-gone") {
                    // A folder taken out whose delete was cut short: its
                    // locked files' flags lifted inside it before the delete
                    // is finished (U4c-4).
                    ReferenceLock.clearLock(at: stagedURL)
                }
                if !UndoSwap.removeStaged(stagedURL) {
                    allGone = false
                }
            }
        }
        return allGone
    }
}

/// The listing a tree op of a step recorded for its folder, and the rule
/// it was read by (#899 U4c-5): what a folder set aside must still be,
/// read the same way, for recovery to call it the one the step made.
nonisolated struct UndoAsideListing: Equatable, Sendable {

    // MARK: - Stored properties

    let sha: String

    let rule: UndoTreeListing.Rule
}

/// A teacher's folder recovery found set aside by a dead process, as it is
/// about to be put back or kept under a visible name.
nonisolated struct UndoAsideFolder: Equatable, Sendable {

    // MARK: - Stored properties

    /// Where it belongs.
    let place: URL

    /// The hidden name it was found under.
    let hiddenName: String

    /// Where it is as it is reported: under its hidden name, since the
    /// report comes before the rename.
    let foundAt: URL

    /// Nil when it is being put back in its place; otherwise the visible
    /// name beside it that it is being kept under, because something else
    /// holds its place.
    let keptAs: URL?

    /// Whether its listing was the one the step recorded.
    let matched: Bool

    // MARK: - Computed properties

    /// True when it is being put back in its place.
    var putBack: Bool {
        return keptAs == nil
    }
}

/// How an undo or a redo went.
nonisolated enum UndoOutcome: Equatable, Sendable {
    /// `leftApart`: what stands apart from the step and was left where it
    /// is (a rollover's marker after a deploy filled its place, a deploy set
    /// for later whose moment has gone by), by place, for U7 to say once
    /// (Russell's ruling of 2026-11-19 on Q3). Empty for every other step.
    ///
    /// `startsAtTheNextLogin`: the deploys set for later this put back
    /// whose file is written and which macOS would not take now (#1062: the
    /// one job reads that file at the next login), by target: each starts the
    /// next time the teacher logs in, and will not run at its moment unless
    /// they log out and in before it
    /// (`AssistWording.undoScheduleStartsAtTheNextLogin`; the re-review of U3b's
    /// fixes, LOW 2). Empty for every other step.
    case undone(seq: Int, leftApart: [String] = [], startsAtTheNextLogin: [String] = [])
    case redone(seq: Int, leftApart: [String] = [], startsAtTheNextLogin: [String] = [])
    case nothingToUndo
    case nothingToRedo
    /// A newer step is still being made, undone or redone
    /// (`undo.wording.anotherChangeIsUnderWay`).
    case anotherChangeIsUnderWay
    /// The step's working folder cannot be reached, or the list holds at or
    /// above the head something this version cannot read: greyed, plain
    /// "Undo", nothing said (ruling 10; the director's ruling 1).
    case notAvailable
    /// Refused, nothing written to the pages. For an Undo whose page was
    /// changed by hand, or whose content is missing, `clearedTheList` is true
    /// (ruling 13; `UndoSwitch.undoRefusedForMissingContentClearsTheList`);
    /// for a Redo refused either way, only the redo branch is dropped
    /// (ruling 20) and it is false.
    case refused(UndoRefusal, clearedTheList: Bool)
    /// The list itself could not be read or written.
    case listUnavailable
    /// A test stopped it at a kill point.
    case stoppedByATest
}

/// The step an Undo or Redo was judged on before its lease was taken (#899
/// u7-10c, LOW 1 of the sweep of window int28): the list's move acts on
/// that step alone, and answers that another change is under way when it
/// finds any other, so nothing moves without the lease the judging took.
nonisolated enum UndoJudgedStep: Equatable, Sendable {
    /// No judging came first: the move acts on whatever step it finds.
    case notJudged
    /// The judging found no step to move, so took no lease.
    case noStep
    /// The judging found this step and took its lease.
    case numbered(Int)
    /// This step alone, taken back for a teacher who did not press Undo
    /// (Cancel at Deploy, #1068): under later steps too when none writes a
    /// file of its own (`UndoTakenBack.answer`), and a refusal never clears
    /// the list, since nothing says it.
    case takingBack(Int)
}

/// Why the whole list was cleared: the `reason` of a `cleared` line.
///
/// The reasons this version WRITES. A reader never checks one: a `cleared`
/// line clears whatever its reason says, a reason no reader knows included
/// (the director's ruling 1 on U1's third round), so a later version can
/// clear for a reason of its own. A deploy and sharing unit plans are not
/// on the list and clear nothing (rulings 17 and 18, which replaced 14 and
/// 16): whether a step was deployed since is read from the published-pages
/// record when Undo is offered (`UndoWebsite`), never written into the
/// journal.
nonisolated enum UndoClearing: String, Sendable, CaseIterable {
    /// Undo refused the newest step because what it changed was changed by
    /// hand since (ruling 13).
    case changedSince
    /// A step's process died part way and recovery could not put the step
    /// wholly back (the director's ruling 7 on U1's first reviews, and 4 on
    /// its second).
    case interrupted
    /// Undo refused the newest step because content it needs is missing
    /// from the list, which can never come back: refused once with its
    /// reason, then the list is cleared, as ruling 13 does for a hand edit
    /// (held question M9, built behind
    /// `UndoSwitch.undoRefusedForMissingContentClearsTheList`).
    case contentMissing
    /// Written by no version since M0 (one mode, Round 25 number 2), and
    /// still read: a list that holds one clears as it always did.
    case wentLive
    /// The no-folder list's steps were moved onto the first working folder
    /// opened (#899 M5, Round 27 number 4).
    case handedOver
}

/// Undo, Redo and clearing, as the list does them.
nonisolated extension UndoJournal {

    // MARK: - Functions

    /// Undoes the newest step: the only one that can be (ruling 9).
    ///
    /// `places` are where an `external` op reads and writes (the app's own
    /// preferences; a test passes its own). Each `recompute` op is run by its
    /// maintainer's registered runner after the swaps (`UndoMaintainers`).
    func undoNewest(
        judged: UndoJudgedStep = .notJudged,
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces()
    ) -> UndoOutcome {
        return move(.backward, judged: judged, resolveRoot: resolveRoot, places: places)
    }

    /// Undo, then the re-derivation of every file the undone step keeps true
    /// by a rule, awaited on whatever actor each maintainer's runner needs
    /// (the front page's is the main actor), AFTER the journal's work and
    /// outside its lock. Any step recovery settled first is re-derived too.
    /// This is the entry point the app uses (U7); `undoNewest` alone never
    /// re-derives.
    @concurrent
    func undoNewestAndRederive(
        judged: UndoJudgedStep = .notJudged,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces()
    ) async -> UndoOutcome {
        await UndoRecovery.recoverAndRederive(self, resolveRoot: resolveRoot, places: places)
        let outcome: UndoOutcome = undoNewest(judged: judged, resolveRoot: resolveRoot, places: places)
        if case .undone(let seq, _, _) = outcome {
            await UndoMaintainers.rederive(stepNumbered: seq, in: self, resolveRoot: resolveRoot)
            // Nothing is remembered of a hide taken back at Deploy, so what
            // an earlier change left behind stays remembered (#1175).
            if judged != .takingBack(seq) {
                FrontPageLeftBehind.forget(afterTheUndoOf: seq, in: self, resolveRoot: resolveRoot)
            }
        }
        return outcome
    }

    /// Redo, then the re-derivation, as `undoNewestAndRederive`.
    @concurrent
    func redoNewestAndRederive(
        judged: UndoJudgedStep = .notJudged,
        resolveRoot: @escaping @Sendable (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces()
    ) async -> UndoOutcome {
        await UndoRecovery.recoverAndRederive(self, resolveRoot: resolveRoot, places: places)
        let outcome: UndoOutcome = redoNewest(judged: judged, resolveRoot: resolveRoot, places: places)
        if case .redone(let seq, _, _) = outcome {
            await UndoMaintainers.rederive(stepNumbered: seq, in: self, resolveRoot: resolveRoot)
        }
        return outcome
    }

    /// Redoes the most recently undone step.
    func redoNewest(
        judged: UndoJudgedStep = .notJudged,
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root,
        places: UndoExternalPlaces = UndoAppPlaces()
    ) -> UndoOutcome {
        return move(.forward, judged: judged, resolveRoot: resolveRoot, places: places)
    }

    /// What Undo or Redo would act on now: for the menu, which greys the
    /// item for anything but a step. A step any of whose leases (`holds`, or
    /// every course a step with no course removes, #1127) is held by
    /// this copy's own work (`inThisCopy`, read on the main actor) or by
    /// another program's lease is `heldElsewhere` (#899 u7-12).
    func availability(
        _ direction: UndoDirection,
        inThisCopy: UndoHoldsInThisCopy,
        ownPID: Int32 = getpid(),
        resolveRoot: (UndoWorkingFolder) -> URL? = UndoReach.root
    ) -> UndoAvailability {
        guard let fold = try? read() else {
            return .notReadable
        }
        let offer: UndoOffer = fold.offer(now: now(), givenUpOnHere: movesGivenUpOnHere(in: fold, ownPID: ownPID))
        let answer: UndoAvailability = direction == .backward ? offer.undo : offer.redo
        guard case .step(let record) = answer else {
            return answer
        }
        let leases: [UndoStepLease] = UndoStepLease.of(record.step, resolveRoot: resolveRoot)
        if UndoLeaseCheck.isAnyHeld(leases, inThisCopy: inThisCopy, ownPID: ownPID) {
            return .heldElsewhere(record)
        }
        return answer
    }

    /// The folder moves this process gave up on part way (#1111 part a2):
    /// in flight, made by this very process, noted here. The menu offers
    /// each as it will be once settled; a step another live process holds
    /// is never among them.
    func movesGivenUpOnHere(in fold: UndoFold, ownPID: Int32) -> Set<Int> {
        var seqs: Set<Int> = []
        for record in fold.inFlight where record.phase == .undoing || record.phase == .redoing {
            if record.process?.pid == ownPID && UndoStepsLeftHere.holds(record.step.seq, in: self) {
                seqs.insert(record.step.seq)
            }
        }
        return seqs
    }

    /// The step a move acts on now, asked twice in one move: to plan it, and
    /// as it is said to be under way.
    private func stepToMove(_ direction: UndoDirection, judged: UndoJudgedStep, fold: UndoFold) -> UndoAvailability {
        let offer: UndoOffer = fold.offer(now: now())
        if case .takingBack(let seq) = judged {
            return UndoTakenBack.answer(seq, offer: offer, fold: fold)
        }
        return direction == .backward ? offer.undo : offer.redo
    }

    private func move(
        _ direction: UndoDirection,
        judged: UndoJudgedStep,
        resolveRoot: (UndoWorkingFolder) -> URL?,
        places: UndoExternalPlaces
    ) -> UndoOutcome {
        // 1. Find the step, inside the lock, with recovery run first.
        let found: UndoAvailability
        var leftNewest: UndoRefusal? = nil
        do {
            (found, leftNewest) = try withLock { writer -> (UndoAvailability, UndoRefusal?) in
                // A folder move this process gave up on part way is moved
                // back and settled first (#1111 part a2), its mark then
                // forgotten, before the new move begins.
                UndoRecovery.run(writer, resolveRoot: resolveRoot, places: places, settlingMovesGivenUpHere: true)
                UndoStepsLeftHere.keepOnlyThoseStillInFlight(writer)
                let answer: UndoAvailability = stepToMove(direction, judged: judged, fold: writer.fold)
                var left: UndoRefusal? = nil
                if case .anotherChangeIsUnderWay(let busy) = answer {
                    left = writer.leftByRecovery[busy.step.seq]
                }
                return (answer, left)
            }
        } catch {
            return .listUnavailable
        }
        // The newest step is a gone process's, and recovery has just tried
        // it at once and left it (a file in use, a page it cannot read now):
        // nothing is under way, so the answer is that refusal, naming the
        // file, with the list kept and tried again at the next Undo or Redo,
        // and one trail line (the W3 review's LOW 4, matched from Windows).
        if case .anotherChangeIsUnderWay(let busy) = found, let leftNewest {
            UndoTrailHook.leftNewestLine?(busy.step.course ?? "", busy.step.section, direction == .backward, leftNewest)
            return .refused(leftNewest, clearedTheList: false)
        }
        let record: UndoStepRecord
        switch found {
        case .nothing:
            return direction == .backward ? .nothingToUndo : .nothingToRedo
        case .notReadable:
            return .notAvailable
        case .heldElsewhere:
            // The fold never answers it: a lease is judged by
            // `availability` and `UndoLeaseTaking`, outside the list.
            return .anotherChangeIsUnderWay
        case .anotherChangeIsUnderWay(let busy):
            // A dead process's step whose folder cannot be reached is not
            // "under way": it waits for its folder, and Undo is greyed.
            if let process = busy.process, !processIsAlive(process) {
                if let folder = busy.step.workingFolder, resolveRoot(folder) == nil {
                    return .notAvailable
                }
                // Nothing is under way: a dead step that keeps a file true
                // by a rule waits for a recovery that re-derives it (or for a
                // runner to exist), which this plain path is not. Not
                // available, never "under way" for ever (the third hard
                // review of U2b, LOW 2).
                if UndoRecovery.keepsAFileTrue(busy.step) {
                    return .notAvailable
                }
            }
            return .anotherChangeIsUnderWay
        case .step(let step):
            record = step
        }
        // The step judged alone (#899 u7-10c): a step other than the one
        // whose lease was taken, or one found where the judging found none,
        // is another change made meanwhile, and nothing of it is moved.
        switch judged {
        case .numbered(let judgedSeq), .takingBack(let judgedSeq):
            if judgedSeq != record.step.seq {
                return .anotherChangeIsUnderWay
            }
        case .notJudged, .noStep:
            break
        }
        if judged == .noStep {
            return .anotherChangeIsUnderWay
        }
        let seq: Int = record.step.seq
        guard let root = UndoCheck.root(of: record.step, resolveRoot: resolveRoot) else {
            return .notAvailable
        }
        // Never undone or redone with its re-derivation skipped: until the
        // app registers a maintainer's runner, its steps are not available.
        if !UndoMaintainers.canRun(record.step.ops) {
            return .notAvailable
        }

        // 1b. A folder held by a zip (#899 u7-2) is unzipped beside its
        // place and checked against its listing first: a zip gone, replaced
        // or holding another folder leaves the step greyed, with nothing
        // written and the list kept, never refused. What the unzip leaves
        // beside the place is removed however this ends.
        let unpacked: (takingIn: [String: URL], answer: UndoHeldByAnswer) = UndoHeldByZip.unpack(
            record.step, direction: direction, root: root, owner: process
        )
        if unpacked.answer != .available {
            return .notAvailable
        }
        if UndoKillPoints.stopsHere(.afterTheUnzip) {
            return .stoppedByATest
        }
        defer {
            UndoHeldByZip.tidy(record.step, root: root)
        }

        // 1c. A course's contents replaced in place (#899 u7-5a): judged by
        // the course's listing and by its zips' identity, never opened here;
        // anything else greys the step, with nothing written and the list
        // kept, never refused.
        if !UndoReplaceContents.isAvailable(record.step, direction: direction, root: root) {
            return .notAvailable
        }

        // 2. Check every op, writing nothing. Content the list no longer
        // holds is taken from a kept original of the step's own whose hash
        // matches, as recovery does (`undo.rule.recovery`).
        // A kept original that cannot be read just now may be the one: then
        // the answer is "cannot tell now", the list kept, never content
        // missing, which clears it (the first review of U3c, LOW 5).
        var keptOriginalNotRead: String? = nil
        let keptOriginal: (String, String) -> Data? = UndoRecovery.keptOriginal(
            of: record.step, root: root,
            couldNotRead: { path in
                if keptOriginalNotRead == nil {
                    keptOriginalNotRead = path
                }
            }
        )
        var uses: [UndoKeptOriginalUse] = []
        let plan: UndoPlan = UndoCheck.plan(
            record.step.ops, direction: direction, root: root, journal: self, places: places,
            keptOriginal: keptOriginal,
            keptOriginalUsed: { use in uses.append(use) },
            leavesApart: true,
            ownSeq: record.step.seq,
            takingIn: unpacked.takingIn
        )
        if UndoKillPoints.stopsHere(.afterTheCheck) {
            return .stoppedByATest
        }
        guard case .ready(let targets, let recomputes, let leftApart) = plan else {
            if case .refused(let refusal) = plan {
                if refusal == .notReadable {
                    return .notAvailable
                }
                if case .contentMissing = refusal, let keptOriginalNotRead {
                    return .refused(.cannotTellNow(path: keptOriginalNotRead), clearedTheList: false)
                }
                return .refused(refusal, clearedTheList: answerARefusal(refusal, of: seq, direction: direction, judged: judged))
            }
            return .listUnavailable
        }

        // 3. Say it is under way, as long as it is still the one to move.
        let starting: UndoEventKind = direction == .backward ? .undoing : .redoing
        let ending: UndoEventKind = direction == .backward ? .undone : .redone
        let phase: UndoPhase = direction == .backward ? .undoing : .redoing
        var notTaken: UndoWhatTheListCouldNotTake = UndoWhatTheListCouldNotTake(outgoingOf: [], keptOriginalsHolding: [])
        do {
            try withLock { writer in
                let stillTheOne: UndoAvailability = stepToMove(direction, judged: judged, fold: writer.fold)
                guard case .step(let current) = stillTheOne, current.step.seq == seq else {
                    throw UndoJournalError.notTheNewestStep(seq)
                }
                // What the kept originals give, and what the swap sets aside
                // for the other direction, into the list first (the first
                // review of U3c, MEDIUM).
                notTaken = UndoRecovery.storeWhatKeptOriginalsGive(uses, writer)
                // And what any other page's swap takes off it, when the
                // other direction needs it and the list lacks it: never an
                // only copy deleted (U3c review 3, LOW 3).
                var outgoingOf: [String] = notTaken.outgoingOf
                for path in UndoRecovery.storeWhatTheOtherDirectionNeeds(targets, of: record.step, direction: direction, root: root, writer) {
                    if !outgoingOf.contains(path) {
                        outgoingOf.append(path)
                    }
                }
                notTaken = UndoWhatTheListCouldNotTake(outgoingOf: outgoingOf, keptOriginalsHolding: notTaken.keptOriginalsHolding)
                // Netlify's one page, uploaded as a draft before the lock,
                // named before it goes live (#1071 D4d).
                let drafts: [String: UndoJSON]? = direction == .backward ? (places as? UndoMovePlaces)?.standIns.everyDraft() : nil
                try writer.append(UndoEventLine(seq: seq, event: starting, process: process, stoodIn: drafts))
                try writer.sync()
            }
        } catch UndoJournalError.notTheNewestStep {
            return .anotherChangeIsUnderWay
        } catch {
            return .listUnavailable
        }
        if UndoKillPoints.stopsHere(direction == .backward ? .afterUndoing : .afterRedoing) {
            return .stoppedByATest
        }

        // 4. Swap, then re-derive the files kept true by a rule.
        let label: String = "\(seq)-" + (direction == .backward ? "undo" : "redo")
        // What the check left apart, then what the swap could not set and
        // left apart (a deploy set for later launchd refused).
        var everyPlaceLeftApart: [String] = leftApart
        var everyScheduleStartingAtTheNextLogin: [String] = []
        // A course's contents replaced in place (#899 u7-5a): moved first,
        // by `RestoreSwap.restore` with the other zip, its record naming this
        // step. Stopped part way (the restore could not put every item
        // back): the step stays in flight, and recovery settles the course
        // with `RestoreSettle` before it judges the step. Anything else the
        // restore throws leaves that course as it was: what moved before it
        // is put back by the same restore the other way, and only then does
        // the attempt close failed, greyed; anything not put back leaves the
        // step in flight for recovery, never failed while half applied
        // (the review of u7-5a, HIGH).
        var contentsMoved: [UndoOp] = []
        var stepID: String = ""
        if UndoReplaceContents.holdsOne(record.step) {
            do {
                stepID = "\(try computerID())-\(seq)"
            } catch {
                JournaledWrite.finish(seq: seq, with: .failed, phase: phase, reason: "refused", in: self)
                return .notAvailable
            }
        }
        for op in record.step.ops where op.knownKind == .replaceContents {
            do {
                try UndoReplaceContents.perform(op, direction: direction, root: root, journalStep: stepID, in: record.step)
                contentsMoved.append(op)
            } catch RestoreSwap.Failure.stoppedPartWay {
                return .refused(.cannotTellNow(path: op.path ?? ""), clearedTheList: false)
            } catch {
                if !UndoReplaceContents.putBack(
                    contentsMoved, movedGoing: direction, root: root, journalStep: stepID, in: record.step
                ) {
                    return .refused(.cannotTellNow(path: op.path ?? ""), clearedTheList: false)
                }
                JournaledWrite.finish(seq: seq, with: .failed, phase: phase, reason: "refused", in: self)
                return .notAvailable
            }
        }
        // A live upload (Cloudflare Pages' one page) is named on a line the
        // moment it is made, so a cut-off Undo can be settled (#1071 D4d).
        let moving: UndoMovePlaces? = places as? UndoMovePlaces
        if direction == .backward, let moving {
            let list: UndoJournal = self
            let owner: UndoProcess = process
            moving.standIns.writeAtTheUpload({ (stoodIn: [String: UndoJSON]) in
                do {
                    _ = try list.withLock(waitingAtMost: UndoSwitch.finishWaitSeconds) { (writer: UndoJournalWriter) in
                        try writer.append(UndoEventLine(seq: seq, event: .undoing, process: owner, stoodIn: stoodIn))
                        try writer.sync()
                    }
                } catch {
                    // Round 30 (D4d's review, LOW 2): never swallowed; the
                    // `undone` line still names the one page.
                    let line: String = ActivityTrail.actionMetAnErrorLine(
                        action: "Undo", step: "naming the one page at its upload", about: nil,
                        errorKind: ActivityTrail.errorKind(error), next: "The undone line names it instead."
                    )
                    ActivityTrail.note(.actionMetAnError, line)
                }
            })
        }
        let swapped: UndoSwapResult = UndoSwap.swap(
            targets, label: label, places: places, root: root,
            keepingTheOriginalsOf: Set(notTaken.outgoingOf),
            unlocksPlantoirsOwn: true,
            leaveApart: { place in
                everyPlaceLeftApart.append(place)
            },
            startsAtTheNextLogin: { place in
                everyScheduleStartingAtTheNextLogin.append(place)
            }
        )
        switch swapped {
        case .refused(let refusal):
            // The other targets were put back by the swap itself; a course's
            // contents already moved are put back by the restore the other
            // way before the attempt closes failed. Not put back: left in
            // flight for recovery (the review of u7-5a, HIGH).
            if !UndoReplaceContents.putBack(
                    contentsMoved, movedGoing: direction, root: root, journalStep: stepID, in: record.step
                ) {
                return .refused(refusal, clearedTheList: false)
            }
            JournaledWrite.finish(seq: seq, with: .failed, phase: phase, reason: "refused", in: self)
            // Caught at the swap rather than the check: the same hand edit,
            // so the same answer (rulings 13 and 20; the core review's M2).
            return .refused(refusal, clearedTheList: answerARefusal(refusal, of: seq, direction: direction, judged: judged))
        case .notPutBack(let refusal, _):
            // Left IN FLIGHT (`undoing` or `redoing` with no closing event),
            // never `failed` and never a clearing: recovery settles it from
            // the content once this process is gone (`undo.rule.recovery`).
            // A deploy's folder left part moved is noted as given up on
            // here, now the move has returned (#1111 part a2): the menu
            // keeps the item, and choosing it settles the step first.
            if UndoFolderDeploy.movesAFolder(record.step) {
                UndoStepsLeftHere.note(seq, in: self)
            }
            return .refused(refusal, clearedTheList: false)
        case .stoppedByATest:
            return .stoppedByATest
        case .swapped:
            break
        }
        if UndoKillPoints.stopsHere(direction == .backward ? .beforeUndone : .beforeRedone) {
            return .stoppedByATest
        }
        // The built site of a renamed course lives outside the working
        // folder and is no op of the step: it follows the course's folder
        // here, as the rename itself carries it (#1074), before the step is
        // closed, so a stop here is one recovery still finishes (#1158).
        if !BuildOutputLocation.followRenamedCourse(record.step.ops, direction: direction, workingFolder: root)
            || UndoKillPoints.stopsHere(.afterTheBuiltSiteMoved) {
            return .stoppedByATest
        }
        // The files kept true by a rule are re-derived by the caller once
        // this answers, outside the lock and off this thread
        // (`undoNewestAndRederive`, `UndoMaintainers`).
        _ = recomputes
        if !uses.isEmpty {
            // The kept original it was put back from is now a copy of its
            // page, and its bytes are in the list: nothing of the step's is
            // left beside it but what the list could not take. A kept
            // original whose bytes the list would not take stays, though its
            // page holds the same: the next move the other way would leave
            // them in no file (the second review of U3c, MEDIUM).
            UndoRecovery.tidyStagedFiles(
                of: record.step, root: root, keepingOnlyCopies: true,
                keepingCopiesHolding: notTaken.keptOriginalsHolding
            )
        }
        let made: [String: UndoJSON]? = direction == .backward ? moving?.standIns.everyMade() : nil
        JournaledWrite.finish(seq: seq, with: ending, phase: nil, reason: nil, in: self, stoodIn: made)
        if !notTaken.outgoingOf.isEmpty {
            // One kept copy per content per page, never a pile (U3c review
            // 3, LOW 1).
            UndoRecovery.removeSupersededKeptCopies(of: record.step, root: root, paths: notTaken.outgoingOf, newestLabel: label)
        }
        if !notTaken.isEmpty {
            // The list could not take all the step needs. The step stays on
            // the list with the other direction offered, resting on what is
            // kept beside its pages, as recovery's does (Russell's ruling of
            // 2026-11-20, night): if that file is gone or changed by then,
            // that Undo or Redo is refused then, with its true sentence, and
            // the list answers that refusal as any other. Nothing is dropped
            // or cleared here, so this line is written from one state.
            var keptOfWhatItHeld: [String] = []
            var keptOfWhatItHoldsNow: [String] = []
            var pathsOfTheStep: [String] = []
            for op in record.step.ops {
                if let path = op.path, !pathsOfTheStep.contains(path) {
                    pathsOfTheStep.append(path)
                }
            }
            for path in pathsOfTheStep {
                let place: URL = UndoPlacePath.url(root: root, relative: path)
                // Each kept file by its path in the working folder, so two
                // pages with the same name in two folders stay two (the
                // part-two review of U4b, LOW 4).
                let folder: String = (path as NSString).deletingLastPathComponent
                for keptURL in UndoRecovery.keptOriginalFiles(of: record.step, beside: place) {
                    let name: String = UndoPlacePath.lastPart(of: keptURL.path)
                    let kept: String = folder.isEmpty ? name : folder + "/" + name
                    if keptOfWhatItHeld.contains(kept) || keptOfWhatItHoldsNow.contains(kept) {
                        continue
                    }
                    if notTaken.outgoingOf.contains(path) && UndoSwap.isStaged(name, label: label) {
                        keptOfWhatItHeld.append(kept)
                    } else if UndoSwap.holdsAnyOf(notTaken.keptOriginalsHolding, keptURL) {
                        keptOfWhatItHoldsNow.append(kept)
                    }
                }
            }
            // Page by page: "from what was kept beside it" only of a page a
            // use names (U4b part one's review, LOW 1), by its path in the
            // working folder, as `UndoTrail.pageOfKept` gives a kept file's
            // page (the part-two review, LOW 4).
            var putBackFromAKeptOriginal: [String] = []
            for use in uses {
                if !putBackFromAKeptOriginal.contains(use.path) {
                    putBackFromAKeptOriginal.append(use.path)
                }
            }
            UndoTrailHook.keptWhatItReplacedLine?(
                record.step.course ?? "", record.step.section, direction == .backward, keptOfWhatItHeld, keptOfWhatItHoldsNow,
                putBackFromAKeptOriginal, pathsOfTheStep
            )
        }
        // Only now, the whole swap in and the step closed, the trail says a
        // schedule put back starts at the next login (round four, LOW 4).
        for place in everyScheduleStartingAtTheNextLogin {
            places.noteItStartsAtTheNextLogin(place)
        }
        if direction == .backward {
            return .undone(seq: seq, leftApart: everyPlaceLeftApart, startsAtTheNextLogin: everyScheduleStartingAtTheNextLogin)
        }
        return .redone(seq: seq, leftApart: everyPlaceLeftApart, startsAtTheNextLogin: everyScheduleStartingAtTheNextLogin)
    }

    /// What a refusal that can never succeed does to the list. The page was
    /// changed by hand, or content the step needs is missing from the list:
    /// an Undo clears it (ruling 13, and for missing content
    /// `UndoSwitch.undoRefusedForMissingContentClearsTheList`), a Redo drops
    /// only the redo branch (ruling 20). A file in use leaves the list as it
    /// was, to be tried again. True when it cleared.
    private func answerARefusal(
        _ refusal: UndoRefusal, of seq: Int, direction: UndoDirection, judged: UndoJudgedStep
    ) -> Bool {
        if case .takingBack = judged {
            return false
        }
        let reason: UndoClearing
        switch refusal {
        case .changedSince, .websiteBeforeUnknown:
            reason = .changedSince
        case .contentMissing:
            if direction == .backward && !UndoSwitch.undoRefusedForMissingContentClearsTheList {
                return false
            }
            reason = .contentMissing
        case .fileIsInUse, .couldNotWrite, .notReadable, .cannotTellNow:
            return false
        }
        if direction == .backward {
            return (try? clearAfterARefusal(of: seq, reason: reason)) == true
        }
        try? dropTheRedoBranchAfterARefusal(of: seq)
        return false
    }

    /// Ruling 20: the refused step is still the one Redo offers, so it and
    /// every undone step above it are dropped, and Redo has nothing until
    /// the next undo. Undo is untouched.
    private func dropTheRedoBranchAfterARefusal(of seq: Int) throws {
        try withLock { writer in
            guard writer.fold.offer(now: now()).redoCandidate?.step.seq == seq else {
                return
            }
            for record in writer.fold.stepsOnTheList where record.phase == .undone && record.step.seq >= seq {
                try writer.append(UndoEventLine(seq: record.step.seq, event: .dropped, reason: "redoRefused"))
            }
        }
    }

    /// Ruling 13: the refused step is still the head, so the list is cleared.
    private func clearAfterARefusal(of seq: Int, reason: UndoClearing) throws -> Bool {
        return try withLock { writer -> Bool in
            if writer.fold.offer(now: now()).head?.step.seq != seq {
                return false
            }
            try writer.append(UndoEventLine(seq: writer.fold.highestSeq, event: .cleared, reason: reason.rawValue))
            UndoRecovery.run(writer, trySwapsNow: false, resolveRoot: UndoReach.root)
            UndoPruning.prune(writer)
            return true
        }
    }
}

// MARK: - A replacement pair (#899 u7-7a)

nonisolated extension UndoCheck {

    // MARK: - Functions

    /// Where a replacement pair stands (opKinds.wholeOps' second exception),
    /// judged as one place, as a move is judged by its two places: after
    /// when the place holds the createTree's folder (by its rule: its
    /// listing, or as made), before when it holds the removeTree's, cannot
    /// tell when either reading cannot be made now, and changed since for
    /// anything else, nothing at the place included. Its ops are then
    /// moved in their order, the folder there taken out first and the
    /// other made in its place, so one rename aside and one rename in
    /// (`UndoCheck.plan`, `UndoSwap.swap`).
    static func replacementPairState(
        removal: UndoOp, creation: UndoOp, root: URL, places: UndoExternalPlaces, journal: UndoJournal? = nil
    ) -> UndoOpState {
        let made: UndoOpState = UndoCheck.wholeState(of: creation, root: root, places: places, journal: journal)
        if made == .after {
            return .after
        }
        let removed: UndoOpState = UndoCheck.wholeState(of: removal, root: root, places: places, journal: journal)
        if removed == .before {
            return .before
        }
        if made == .cannotTell || removed == .cannotTell {
            return .cannotTell
        }
        return .neither
    }
}
